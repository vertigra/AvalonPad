# AvalonPad

Монорепа: WPF-оболочка (докинг-каркас) и два приложения на её базе — **AdamPad** (приложение к роботу) и **WindowPad** (приложение к БД и окнам). Стек: **.NET 10 + AvalonDock 5 + MVVM (CommunityToolkit.Mvvm) + DI (Microsoft.Extensions.Hosting)**.

Правило репозитория: *изменения, нужные обоим приложениям, делаются в базе; изменения под конкретный проект — в его приложении (WinExe/Core).* Границей между «базой» и «проектом» служит не ветка, а граница сборки. Подробная архитектура, сценарии расширения и история решений — в [docs/architecture.md](docs/architecture.md).

## Стек технологий

| Компонент | Версия | Назначение |
|---|---|---|
| .NET 10 (`net10.0-windows`) | — | `LangVersion=latest`, nullable enable |
| Dirkster.AvalonDock (+ Serializer.Xml, + Themes.VS2013) | 5.0.1 | классический `DockingManager` с `DocumentsSource` / `AnchorablesSource` |
| CommunityToolkit.Mvvm | 8.4.2 | `[ObservableProperty]`, `[RelayCommand]`, `IMessenger`/`WeakReferenceMessenger` |
| Microsoft.Extensions.DependencyInjection / Hosting / Logging.Abstractions | 10.0.13 | Generic Host, DI, абстракции логирования |
| Serilog (+ Sinks.Async / File / Console / Extensions.Hosting) | 4.4.0 | файловый лог + кастомный `ObservableSink` для панели «Вывод» |
| Microsoft.Web.WebView2 | 1.0.4370.26 | базовый документ-браузер в Shell; пакет — только SDK-обёртка, движок рендеринга даёт системный Evergreen Runtime |

Стиль кода: file-scoped namespaces во всех 66 `.cs`-файлах решения (14 `.xaml`).

## Структура решения (`AvalonPad.slnx`)

```text
AvalonPad.slnx
├── src/base/                            — база, общая для приложений
│   ├── AvalonPad.Core.AvalonDock/       — каркас докинга: обёртки над AvalonDock
│   ├── AvalonPad.Core/                  — доменные сервисы, базовые VM, модели
│   └── AvalonPad.Shell/                 — WPF-каркас: BaseMainViewModel, DockingArea,
│                                          базовые документы/панели, персистентность
├── src/apps/
│   ├── AdamPad/
│   │   ├── AdamPad.Core/                — домен робота: AdamPadSettings
│   │   └── AdamPad/                     — WinExe: App, MainView/MainViewModel, свои документы и панели
│   └── WindowPad/
│       ├── WindowPad.Core/              — домен БД: WindowPadSettings
│       └── WindowPad/                   — WinExe: App, MainView/MainViewModel, свои документы и панели
└── docs/                                — architecture.md, code-review.md (в решении как папка /_docs/)
```

## Зависимости проектов

```text
AdamPad (WinExe) ──→ AdamPad.Core ───┐
                                     ├──→ AvalonPad.Core ──→ AvalonPad.Core.AvalonDock ──→ NuGet
WindowPad (WinExe) ─→ WindowPad.Core ┘        ↑
AdamPad (WinExe) ──→ AvalonPad.Shell ─────────┘
WindowPad (WinExe) ─↗
```

Жёсткие правила направлений:

1. `AvalonPad.Core.AvalonDock` — вершина пирамиды: только NuGet-пакеты, внутренних ссылок нет.
2. `AvalonPad.Core` → `AvalonPad.Core.AvalonDock`; `AvalonPad.Shell` → `AvalonPad.Core`.
3. `AdamPad.Core` / `WindowPad.Core` → только `AvalonPad.Core`. Ссылки на Shell у домена нет и не появится.
4. WinExe — только клей: `App.xaml(.cs)`, `MainViewModel : BaseMainViewModel`, `Views/MainView`, свои документы/панели. Предметная логика — в соседнем `*.Core`.
5. Shell не знает приложений в компиляции: контент приходит через **наследование** (VM) и **DataTemplates** в `App.xaml` приложения. Ссылки компиляции — вниз, данные — вверх.
6. Сервисы не знают UI; приложения не видят друг друга (AdamPad никогда не ссылается на WindowPad и наоборот).

## Сборка и запуск

Требования: Windows 10/11, **.NET 10 SDK**.

Для вкладки браузера нужен **WebView2 Runtime (Evergreen)** — системный компонент, обновляется через Windows Update (ставится вместе с Edge; проверка: «Параметры → Приложения → Microsoft Edge WebView2 Runtime»). Если Runtime отсутствует, вкладка браузера остаётся пустой — приложение не падает (инициализацию контрола прерывает сервис-мост `BrowserNavigator`). Пользовательские данные WebView2 по умолчанию пишутся в `<App>.exe.WebView2` рядом с exe.

```bash
dotnet build AvalonPad.slnx
dotnet run --project src/apps/AdamPad/AdamPad     # или src/apps/WindowPad/WindowPad
```

Сборка на не-Windows машине (CI): `dotnet build AvalonPad.slnx -p:EnableWindowsTargeting=true`.

## База: AvalonPad.Core.AvalonDock

Всё, что напрямую зависит от AvalonDock: типы VM, обёртки сервисов, стратегия размещения панелей, модели персистентности.

### Сервисы

| Сервис | Ответственность |
|---|---|
| `IDockingManagerProvider` | Singleton-холдер для `DockingManager` + событие `ManagerChanged`. Ссылку устанавливает `WindowLifecycleService.Attach()` при `Loaded`, очищает при `Closed`. |
| `IDockEventBinder` | Relay-сервис: переводит события AvalonDock (`ActiveContentChanged`, `DocumentClosing`, `AnchorableHidden`, `AnchorableClosed`, `LayoutChanged`) в обычные .NET events. Подписывается через `ManagerChanged`, внутри — двухфазная подписка на `LayoutRoot.Updated`. |
| `IDockWindowService` | Управление `ObservableCollection<AvalonDocumentViewModel>`: `OpenDocument`, `ActivateDocument`, `CloseDocument`, активный документ (`ActiveDocument`). Подписан на `ActiveContentChanged` и `DocumentClosing` — синхронизирует коллекцию с AvalonDock. |
| `ILayoutSerializerService` | `XmlLayoutSerializer` (v5 API). При десериализации неразрешённые элементы помечаются `UnresolvedContentHandling.Remove` — layout старой версии не рвёт запуск. |
| `IThemeFactoryService` | Маппинг `"VS2013Light" \| "VS2013Dark" \| "VS2013Blue"` → `Theme` AvalonDock. Чистая фабрика без состояния. |
| `IWorkspaceService` | JSON-сериализация `WorkspaceState` через `System.Text.Json`. `UnsafeRelaxedJsonEscaping` — кириллица не убегает в `\uXXXX`. |

### ViewModel'и и модели

```text
AvalonDocumentViewModel (partial, ObservableObject)
├── ContentId (по умолчанию "doc-{Guid}"), Title, ToolTip
├── IsActive, IsModified
├── Title автоматически добавляет "*" при IsModified=true
├── virtual SaveToFile() => false
└── virtual ConfirmClose() => true

AvalonToolViewModel (abstract, partial, ObservableObject)
├── Title, ContentId
├── PreferredSide: AnchorSide (Left/Right/Top/Bottom)
├── IsOpen, IsHidden, IsActive
└── Используется LayoutUpdateStrategy для первичного размещения

IPersistableDocument      — контракт документа с динамическим состоянием:
                            SaveState(WorkspaceDocument) / LoadState(WorkspaceDocument);
                            общие поля (ContentId, Title, IsActive, IsModified)
                            сохраняет PersistenceService

ThemeInfo                 — Name + DisplayName (для меню)
WorkspaceState            — List<WorkspaceDocument> + SavedAt
WorkspaceDocument         — ContentId, Title, FilePath, Content, IsModified,
                            IsActive, DocumentTypeName
```

### `LayoutUpdateStrategy`

`ILayoutUpdateStrategy` — первичное размещение новых anchorable в `AnchorablesSource` по `PreferredSide`:

- `Right` / `Left` → создаёт `LayoutAnchorablePane` шириной 260px, добавляет в `RootPanel` (или оборачивает в горизонтальный `LayoutPanel`, если root вертикальный)
- `Bottom` / `Top` → создаёт `LayoutAnchorablePane` высотой 180px, аналогично с вертикальным `LayoutPanel`

> Только для **первичного** позиционирования. Для Show/Hide во время работы используется `ToolboxService`.

### `PanesStyleSelector`

`StyleSelector` для `LayoutItem`. Различает стили для `AvalonToolViewModel` (`LayoutAnchorableItem`) и `AvalonDocumentViewModel` (`LayoutDocumentItem`). В стилях — `TwoWay`-биндинг `IsActive` на `Model.IsActive`.

---

## База: AvalonPad.Core

Доменные сервисы, базовые VM и модели. WPF-типов здесь нет; типы AvalonDock доступны транзитивно через `AvalonPad.Core.AvalonDock` (использование в app-Core запрещено конвенцией).

### Сервисы

| Сервис | Ответственность |
|---|---|
| `IAppPathService` | **Центральный источник путей**. `%AppData%/<имя сборки>/` (fallback `%Temp%/<имя сборки>/` при ошибке создания), `Settings/Workspace/LayoutFileName` + `...FilePath`. Имя берётся через `Assembly.GetEntryAssembly()?.GetName().Name` — библиотека не знает, какое приложение её использует. От него зависят `SettingsService` и `PersistenceService`; больше нигде `Path.Combine(Environment...)` не встречается. |
| `ISettingsService` | Настройки приложения. Конструктор принимает **экземпляр наследника `AppSettings`** и `IAppPathService`: `SettingsService(AppSettings current, IAppPathService paths)`; отражение — по `Current.GetType()`, производные свойства подхватываются автоматически. `Load()` возвращает `Dictionary<имя поля, ошибка>` непрочитанных полей (загрузка не валится целиком); отсутствие файла — `IsFirstRun = true` и запись дефолтов, без исключений. `Save()` — атомарная запись (`appsettings.json.tmp` + `File.Move(overwrite)`); в JSON пишутся комментарии из `[Description]` полей. Владеет `GlobalLevelSwitch` / `OutputPanelSwitch` — runtime-уровни логов Serilog. |
| `ILogService` / `ILogService<T>` | Обёртка над Serilog + общий буфер `LogLines` для панели «Вывод». `LogService<T>` добавляет `SourceContext` через `ForContext<T>()`. |
| `IPersistenceService` | Координатор персистентности: `Restore(Window)`, `Save(Window)` (сохраняют и размеры/состояние окна; финальное сохранение настроек — синхронно, мимо debounce), `ScheduleLayoutSave()` (debounce 500 мс), автосохранение настроек — debounce 500 мс (п. 4.1 code-review.md), событие `RestoreHappened`. Реализация — `PersistenceService` в Shell. |
| `IDialogService` | `MessageBox`: `ShowYesNo`, `ShowYesNoCancel` (диалог «Сохранить изменения?»), информация. |
| `IFileService` | `OpenFileDialog` / `SaveFileDialog` + `ReadAllText` / `WriteAllText` (с созданием директории). |
| `IToolboxService` | Панели: `Register(Type)` / `Get` / `Toggle` / `Show` / `Hide` + `UpdateLastPositions()`. Восстановление позиции панели при Show/Hide — через собственный словарь `mLastPanes` (см. «Ключевые паттерны»). |
| `IThemeService` | Высокоуровневое управление темами: `AvailableThemes`, `CurrentTheme`, `ApplyTheme(name)`. Делегирует создание в `IThemeFactoryService`; при `RestoreHappened` восстанавливает тему из настроек. |
| `IDocumentCatalog` | Единая фабрика документов: `Create(string documentTypeName)` — восстановление из workspace.json по `Type.FullName`; `Create<TDocument>()` — создание из кода приложения через DI (transient); `Register(string, Func<...>)`. Контракт — в Core, реализация — в каждом приложении (`Services/DocumentCatalog.cs`). |

### Модель настроек

```text
AppSettings : ObservableObject (базовый класс, не sealed — AvalonPad.Core)
├── ThemeName, WindowWidth, WindowHeight, IsMaximized
├── EditorFontFamily ("Consolas"), EditorFontSize (14)
├── LogFilePath, RetainedFileCountLimit, FileLogTemplate
└── GlobalLogLevel, OutputLogLevel      ← runtime, управляют LoggingLevelSwitch

AdamPadSettings : AppSettings   ← AdamPad.Core
WindowPadSettings : AppSettings ← WindowPad.Core
```

Статического `appsettings.json` в проекте нет: файл `%AppData%/<App>/appsettings.json` создаётся при **первом запуске** самим `SettingsService.Load()` (обнаруживает отсутствие файла → `IsFirstRun = true` → `Save()` пишет дефолты из инициализаторов свойств). Секция JSON — `"App"`; у полей с `[Description]` в файл пишутся комментарии.

### Базовые ViewModel

```text
BaseDocumentViewModel : AvalonDocumentViewModel
└── внедряет IDialogService; ConfirmClose() → ShowYesNoCancel «Сохранить изменения?»
    (Отмена возвращает true — работа с документом продолжается)

BaseToolboxViewModel : AvalonToolViewModel
└── конструктор (title, contentId) — для наследников в Shell и приложениях
```

---

## База: AvalonPad.Shell

WPF-каркас, который приложения наследуют и используют готовым. Здесь живут WPF-типы (`Window`, `UserControl`, `DockingManager`) и базовые документы/панели без предметных знаний о приложениях.

### Каркас окна

| Класс | Роль |
|---|---|
| `BaseMainViewModel` | База главной VM приложения (abstract): докинг (`Documents` / `ActiveDocument` / `Anchorables`), коллекции меню (`FileMenuItems` / `ToolsMenuItems` / `ThemesMenuItems` / `HelpMenuItems` — подменю «Темы» строится в базе, галочка текущей темы обновляется сама), стандартные команды (`SaveFileCommand`, `CloseDocumentCommand`, `OpenSettingsCommand`, `ExitCommand`, `SetThemeCommand`). Приложение задаёт `AppTitle`, вызывает `RegisterTools(...)` (до восстановления workspace); меню собирается в конструкторе базы (`BuildAppMenuItems` → виртуальные `Append*`, 17.12.2026): свои пункты — в переопределениях `Append*` + вызов base-метода с коллекцией (стандартные «Сохранить/Закрыть документ/---/Выход» добавляет база). Реализует `IWindowLifecycleAware`: `OnWindowLoaded(window)` → `PersistenceService.Restore(window)`, `OnWindowClosed(window)` → `Save(window)`. Наследование VM — и есть контракт «Shell ↔ приложение». |
| `MenuItemViewModel` | Пункт меню: заголовок, команда, горячая клавиша, `CommandParameter`, `IsChecked`; разделитель — `MenuItemViewModel.Separator()`. |
| `DockingArea` (UserControl) | Готовый `DockingManager`: `DocumentsSource` / `AnchorablesSource`, стили `PanesStyleSelector`, стратегия размещения, стартовый layout, применение тем. Окно приложения содержит одну строку `<shellviews:DockingArea/>` — DockingManager и темы не дублируются. |
| `Themes/ShellStyles.xaml` | Общий стиль меню `ShellMenuItemStyle`; приложение подключает словарём в `App.xaml`. |
| `WindowLifecycleService` | Подписка на `Window.Loaded/Closed`: регистрирует `DockingManager` в `IDockingManagerProvider` и уведомляет VM (`IWindowLifecycleAware`). Осознанная абстракция: built-in аналога в WPF / .NET Generic Host нет (`IHostedService` работает на уровне приложения, не окон). |
| `PersistenceService : IPersistenceService` | Пути из `IAppPathService`. `Restore(window)`: событие `RestoreHappened` (тема) → workspace → layout (через `Dispatcher.BeginInvoke(Loaded)` — чтобы `LayoutItem`-ы уже были созданы). `Save(window)`: layout + workspace + размеры окна + финальное сохранение настроек (синхронно, мимо debounce). `ScheduleLayoutSave()` — debounce 500 мс + маршалинг в UI-поток (сериализация трогает `DependencyProperty`). Автосохранение настроек: подписка на `SettingsService.Current.PropertyChanged` → debounce 500 мс (серия изменений — одно сохранение после тишины, образец — `ScheduleLayoutSave`) → `SettingsService.Save()` (п. 4.1 code-review.md). |
| `Messages/OpenSettingsMessage` | Слабосвязанное сообщение `WeakReferenceMessenger`: команда «Настройки» → вкладка настроек. |

### Базовый документ-браузер (сценарии 6.1 и 6.7 в architecture.md)

| Класс | Роль |
|---|---|
| `BaseBrowserViewModel` | Абстрактный каркас переиспользуемой вкладки браузера (п. 6.12 architecture.md): создаётся только наследниками приложения — `new`/`Create<T>()`/DI-резолв базового типа запрещены; имя базового типа в workspace.json старых версий каталог восстанавливает наследником. Адресная строка (`AddressText`), история навигации, «во внешний браузер» (`OpenExternalCommand`), стартовая страница `StartUrl` (по умолчанию `https://www.google.com`). Наследует `AvalonDocumentViewModel` + `IPersistableDocument`: URL вкладки хранится в workspace.json (поле `Content`) и восстанавливается при запуске. VM не знает про WebView2 — управление контролом через мост `IBrowserNavigator` (свойство `Navigator`). Видимостью панели навигации управляет `IsNavigationPanelVisible` (скрывает панель целиком — в т.ч. кастомную, п. 6.11 architecture.md). Ссылки `target="_blank"` внешнее окно не открывают: событие `OpenInNewTabRequested` уходит приложению, и оно решает (AdamPad открывает новую вкладку — наследник, п. 6.7). Команды: `GoCommand` (Enter в адресной строке), `GoHomeCommand`, `GoBackCommand`, `GoForwardCommand`, `ReloadCommand`, `StopCommand`, `OpenExternalCommand`. Ввод без схемы дополняется `https://`. |
| `IBrowserNavigator` | Контракт моста VM → контрол: `CurrentUrl`, `Navigate`, `GoBack`, `GoForward`, `Reload`, `Stop`. |
| `BrowserNavigator` | Мост WebView2 ↔ VM (`AvalonPad.Shell.Services`): реализует `IBrowserNavigator` и транслирует события контрола в VM (заголовок страницы, фактический адрес, состояние загрузки, `NewWindowRequested` → `RaiseOpenInNewTab`). **Transient-сервис DI** (п. 6.8): контейнер выдаёт его вместе с VM — конструктор VM принимает мост параметром и сразу связывает пару, вид привязывает мост к своему контролу (`Attach` + `InitializeAsync` в `Loaded`); до привязки команды — безопасные no-op. Операции навигации защищены try/catch с structured-логированием (`[LoggerMessage]`). При пересоздании вида AvalonDock `Attach` нового контрола перезапускает подписку на события, VM сохраняется. Предметных знаний нет, поэтому живёт в Shell и переиспользуется собственным видом приложения (AdamPad/Views/BrowserView) вместо копирования моста. При отсутствии Evergreen Runtime исключение `EnsureCoreWebView2Async` перехватывается: вкладка остаётся пустой, приложение не падает. |
| `BrowserView` | UserControl с WebView2. Панель навигации — слот: приложение подставляет свою разметку через свойство `NavigationPanel` (AdamPad/Views/BrowserView, п. 6.7), при пустом слоте видна стандартная панель — элемент дерева вида; видимость слота — VM (`IsNavigationPanelVisible`, п. 6.11). Code-behind — один обработчик `Loaded`: находит мост у VM (`vm.Navigator`), привязывает к своему контролу (`Attach`) и инициализирует (`InitializeAsync`). |

> AvalonDock может пересоздать вид вкладки (floating, перенос панели): страница перезагружается, состояние формы/скролла теряется. Для вкладки браузера это допустимо; `BeginNavigation` не переходит, если контрол уже на нужном URL.

### Панель «Свойства» (сценарии 6.4–6.6, 6.10 в architecture.md)

`PropertiesToolboxViewModel` (Shell, singleton, `PreferredSide=Right`) показывает свойства **активного документа любого типа** и следит за `ActiveDocument` через `IDockWindowService`:

- строки таблицы — публичные свойства «простых» типов: строки, числа, bool, перечисления, DateTime/TimeSpan/Guid (и nullable-варианты); сервисы, команды, коллекции в панель не попадают;
- что скрыть и что запретить к правке, решает сам документ стандартными атрибутами `System.ComponentModel`: `[Browsable(false)]`, `[ReadOnly(true)]`, `[DisplayName]`, `[Description]`, `[Category]` — категория рисуется заголовком группы; именованные категории — по алфавиту сверху, «пустая» (без атрибута) — в конец списка без заголовка;
- правимые: строки и числа (TextBox, коммит при потере фокуса), bool (CheckBox); запись через `PropertyInfo` поднимает `PropertyChanged` — все представления документа реагируют как на обычное изменение;
- read-only bool (`[ReadOnly(true)]`, нет сеттера, вычисляемая строка с typeName «bool») показывает **заблокированный флажок** (`EditorKind.BooleanReadOnly`) — состояние видно, правка исключена (`IsEnabled=false`, `Mode=OneWay`); остальные read-only значения — текст (`EditorKind.ReadOnly`);
- значения живые: при каждом `PropertyChanged` активного документа панель перечитывает их (Url, CanGoBack, IsLoading браузера; Content и IsModified редактора);
- **точки расширения**: (1) `protected virtual BuildPropertyRows` — наследник приложения вызывает базу и добавляет свои строки; (2) слот `ExtensionContent` (object) — наследник подставляет свою VM, рендер — DataTemplate приложения по её типу; пустой слот не занимает места; (3) полное переопределение вида — свой UserControl + DataTemplate по типу наследника VM;
- `PropertyItemViewModel(имя, делегат значения, имя типа)` — вычисляемая строка «только чтение» (typeName «bool»/«bool?» — заблокированный флажок), пересчитывается при каждом `PropertyChanged` документа.

Базовые виды панелей Shell: `PropertiesToolView`, `OutputToolView`, `SettingsView` — DataTemplates приложений по умолчанию.

### Панели «Вывод» и «Настройки»

- `OutputToolboxViewModel` (`PreferredSide=Bottom`) — живые логи: `LogLines` из `ILogService<OutputToolboxViewModel>` (тот же `ObservableSink`, что пишет в файл).
- `SettingsViewModel` — singleton-вкладка (`ContentId="SettingsViewModel"`), `IRecipient<OpenSettingsMessage>`: открывает/активирует себя по команде «Настройки». `SaveToFile()` вызывает `SettingsService.Save()`. В `OnStartup` приложения резолвится из DI **до** показа окна — иначе подписчик мессенджера теряется, пока вкладка не создана.

---

## Приложения

### AdamPad

| Файл | Содержимое |
|---|---|
| `ViewModels/MainViewModel.cs` | Наследник `BaseMainViewModel`; меню собирается в переопределениях `Append*`. «Файл»: Новый документ (Ctrl+N), Открыть файл... (Ctrl+O), Новая вкладка браузера (Ctrl+T) + стандартные пункты Shell; «Панели инструментов»: Свойства, Вывод; «Справка»: О программе (`OpenHelpTab` — браузер с README проекта, панель навигации скрыта принудительно, `IsNavigationPanelVisible = false`). Панели: свой «Свойства» + «Вывод». |
| `ViewModels/EditorTabViewModel.cs` | Текстовый редактор: `Content` / `FilePath`, `IsModified` взводится через `OnContentChanging`; реализует `IPersistableDocument` (текст вкладки живёт в workspace.json). |
| `Factories/EditorTabViewModelFactory.cs` | `CreateNew(title, content)` / `CreateFromFile(path)` — создание через `IDocumentCatalog` (единый путь с восстановлением workspace), сама только настраивает экземпляр. |
| `ViewModels/AdamPadPropertiesToolboxViewModel.cs` | Наследник базовой панели «Свойства»: строки отражения базы; вычисляемые строки приложения — точка расширения `BuildPropertyRows` (п. 6.5). |
| `ViewModels/DocumentStatsViewModel.cs` | Сводка активного текстового документа (символы/слова/строки) — подставляется в слот `ExtensionContent` панели (п. 6.6). |
| `Views/AdamPadPropertiesToolView` | Собственная разметка панели «Свойства» (полное переопределение вида, п. 6.6). |
| `ViewModels/BrowserViewModel.cs` | Наследник базового браузера: политика приложения внутри наследника — подписка на `OpenInNewTabRequested` в конструкторе (ссылка `target="_blank"` открывает новую вкладку того же типа через каталог; работает и для вкладок, восстановленных из workspace.json). |
| `Views/BrowserView` (до 17.12.2026 — `AdamPadBrowserView`) | Базовый BrowserView Shell со своей панелью навигации в слоте `NavigationPanel` (сценарий B из docs/avalonpad-navigation-panel.md: разметка совпадает со стандартной панелью, дополнение — индикатор загрузки на `IsLoading`; п. 6.7/6.11); мост — общий transient-сервис `BrowserNavigator` Shell (наследник VM получает его от контейнера через `base(navigator)`, п. 6.8); привязку моста к контролу выполняет code-behind базового BrowserView. |
| `Services/DocumentsFactory.cs` | Регистрации: `EditorTabViewModel`, `SettingsViewModel`, `BrowserViewModel`; имя базового `BaseBrowserViewModel` в workspace.json старых версий маппится на наследника `BrowserViewModel` (базовый тип абстрактный — п. 6.12 architecture.md). |
| `AdamPad.Core/Models/AdamPadSettings.cs` | Настройки приложения — наследник `AppSettings`. |

DataTemplates в `App.xaml` связывают VM с видами: у каждого конкретного типа документа — свой шаблон. Шаблон базового браузера удалён — базовый тип абстрактный (п. 6.12 architecture.md), вкладки старых workspace.json восстанавливаются наследником `BrowserViewModel`.

### WindowPad

| Файл | Содержимое |
|---|---|
| `ViewModels/MainViewModel.cs` | Наследник `BaseMainViewModel`. Меню «Файл»: Новый документ, Открыть файл... + стандартные. Панели — базовые Shell (`PropertiesToolboxViewModel`, `OutputToolboxViewModel`) без наследников. |
| `ViewModels/EditorTabViewModel.cs` (+ View, фабрика) | Редактор — клон AdamPad, реализует `IPersistableDocument`. |
| `Services/DocumentCatalog.cs` | Регистрации: `EditorTabViewModel`, `SettingsViewModel`. |
| `WindowPad.Core/Models/WindowPadSettings.cs` | Наследник `AppSettings`. |

Браузер и собственные наследники панелей в WindowPad не подключены: базовые типы доступны обоим приложениям, но никому не навязаны.

---

## Сценарии расширения (кратко)

| Задача | Механизм | Пункт architecture.md |
|---|---|---|
| Общий тип документа без предметных знаний (браузер) | VM + View в Shell; приложение: DataTemplate + каталог + пункт меню | 6.1 |
| Своя политика вкладки приложения | наследник VM Shell; политика — в конструкторе наследника | 6.7 |
| Мост вида ↔ VM (нужен командам VM) | transient-сервис Shell в ctor базовой VM; вид привязывает свой контрол (`Attach`) | 6.8 |
| Свои строки в панели «Свойства» | наследник VM панели, override `BuildPropertyRows` | 6.5 |
| Дополнение разметки панели без наследования вида | слот `ExtensionContent` + DataTemplate по VM слота | 6.6 |
| Полное переопределение вида | свой UserControl + DataTemplate по типу наследника VM | 6.6 |
| Предметные сервисы (ORM, протокол робота) | `*.Core` → `AvalonPad.Core`; UI-логика — в WinExe | 6.2 |
| Документ стал нужным всем | переезд VM+View в Shell (namespaces не трогать) | 6.3 |

Полные описания с мотивировкой — `docs/architecture.md`, п. 6; правило «куда класть новый код» — п. 5.

## Каркас запуска приложения (образец `App.xaml.cs`)

Общий для AdamPad и WindowPad порядок:

```text
App()
├── new AppPathService()                                — %AppData%/<имя сборки>/
├── new AdamPadSettings() + new SettingsService(settings, appPathService)
├── settingsService.Load()                              — IsFirstRun → Save() дефолтов;
│                                                          ошибки полей — Dictionary<имя, ошибка>
├── Log.Logger = ...File(settings.LogFilePath, levelSwitch: GlobalLevelSwitch)
│                   ...ObservableSink(mUiLogLines, levelSwitch: OutputPanelSwitch)
├── логирование IsFirstRun / ошибок загрузки настроек
└── Host.CreateDefaultBuilder().ConfigureServices(...)
    ├── база: IAppPathService, настройки, Serilog, ILogService(<>), IPersistenceService
    ├── сервисы: IDialogService, IFileService, IWorkspaceService, IMessenger,
    │            IDockingManagerProvider, IDockEventBinder, IWindowLifecycleService,
    │            ILayoutSerializerService, IThemeFactoryService, IThemeService,
    │            IToolboxService, IDocumentCatalog, IDockWindowService
    ├── документы/панели приложения: фабрика редактора, AddTransient<документы>,
    │            singleton панелей (+ свой наследник «Свойств» и VM слота)
    └── MainViewModel + MainView (singleton)

OnStartup
├── mHost.StartAsync()
├── eager-resolve SettingsViewModel (иначе подписчик OpenSettingsMessage теряется)
└── MainView.Show() → Loaded → WindowLifecycleService → OnWindowLoaded → Restore(window)
```

Порядок важен: `MainViewModel` разрешается **до** восстановления workspace — `RegisterTools` в его конструкторе наполняет каталог панелей, а `DocumentCatalog` к моменту restore уже знает фабрики документов.

## Персистентность

Все файлы — в `%AppData%/<имя сборки>/` (AdamPad → `%AppData%/AdamPad/`, WindowPad → `%AppData%/WindowPad/`; при недоступности — `%Temp%/<имя сборки>/`). Пути — только через `IAppPathService`.

| Файл | Содержимое | Когда пишется |
|---|---|---|
| `appsettings.json` | секция `"App"`: JSON текущего класса настроек (`AdamPadSettings` / `WindowPadSettings`), комментарии из `[Description]` | атомарно, с debounce 500 мс: серия изменений настроек — одна запись после тишины (`PersistenceService` → `SettingsService.Save()`); финальное сохранение — при закрытии окна (`Save(window)`, мимо debounce); при первом запуске — самим `Load()` |
| `layout.xml` | позиции панелей и floating-окон (`XmlLayoutSerializer`, неразрешённые элементы удаляются) | debounce 500 мс после `LayoutRoot.Updated`, через `Dispatcher.BeginInvoke` |
| `workspace.json` | `WorkspaceState`: документы (`ContentId`, `Title`, `FilePath`, `Content`, `IsModified`, `IsActive`, `DocumentTypeName`) + `SavedAt` | при закрытии окна (`OnWindowClosed`) |

Восстановление вкладок: для каждого `WorkspaceDocument` вызывается `IDocumentCatalog.Create(DocumentTypeName)`; документ, реализующий `IPersistableDocument`, получает своё динамическое состояние через `LoadState` (редактор — текст и файл, вкладка браузера — URL в поле `Content`). Общие поля (`ContentId`, `Title`, `IsActive`, `IsModified`) восстанавливает `PersistenceService`. Неизвестный тип пропускается с предупреждением — workspace.json старой версии не рвёт запуск.

Событийная цепочка Restore:

```text
App.OnStartup → MainView.Show() → Window.Loaded
    ↓
WindowLifecycleService
    ├── IDockingManagerProvider.Manager = dockManager  → DockEventBinder подписывается
    └── IWindowLifecycleAware.OnWindowLoaded(window)
    ↓
BaseMainViewModel.OnWindowLoaded(window) → PersistenceService.Restore(window)
    ├── RestoreHappened → ThemeService.ApplyTheme(settings.ThemeName)
    ├── RestoreWorkspace → IDocumentCatalog.Create(DocumentTypeName) → LoadState
    └── RestoreLayout → Dispatcher.BeginInvoke(Loaded) → ILayoutSerializerService
```

## Ключевые паттерны

1. **Отслеживание изменений layout.** `IDockEventBinder` подписан на `LayoutRoot.Updated`, а не `manager.LayoutChanged` (последний срабатывает только при полной замене layout). Двухфазная подписка: `manager.LayoutChanged` → переподписка на `Layout.Updated`. `LayoutRoot.Updated` срабатывает при любых структурных изменениях — перемещение, показ/скрытие, dock/undock, смена ширины.
2. **Первичное размещение панелей.** `LayoutUpdateStrategy` ставит новый anchorable по `PreferredSide`: Right/Left → pane 260px, Bottom/Top → 180px. Только первичное размещение; Show/Hide во время работы — `ToolboxService`.
3. **Стиль элементов.** `PanesStyleSelector` различает документы и панели; в стилях — `TwoWay`-биндинг `IsActive` на `Model.IsActive`.
4. **Восстановление позиции панели.** `ToolboxService` ведёт собственный словарь `mLastPanes` (`UpdateLastPositions` на каждый `LayoutRoot.Updated`) и при `Show` кладёт панель в запомненную pane, сбрасывая `PreviousContainer` («не доверяем ему»). Это дублирует встроенный механизм AvalonDock — кандидат на упрощение (см. `docs/code-review.md`, п. 3.3).
5. **Настройки.** `SettingsService` создаётся в `App()` **до** Serilog (логер использует его `LoggingLevelSwitch`); наследники `AppSettings` подхватываются отражением по `Current.GetType()`; атомарная запись; ошибки полей не валят загрузку (`Dictionary<имя, ошибка>`); runtime-уровни логов — через `GlobalLevelSwitch` / `OutputPanelSwitch`.
6. **Создание документов — только через `IDocumentCatalog`**: восстановление workspace — `Create(string)`, код приложения — `Create<T>()`. `new` документа в коде приложения запрещён: обход DI теряет зависимости конструктора и рассинхронизирует два пути создания. Специализированные фабрики (редактор) только настраивают созданный экземпляр.
7. **Окно ↔ VM.** `WindowLifecycleService` — осознанная абстракция (built-in аналога в WPF / Generic Host нет): перекидывает мост между `DockingManager` (ресурс View) и `IDockingManagerProvider` (consumer Core), уведомляет `IWindowLifecycleAware` VM.

## Документация

- [docs/architecture.md](docs/architecture.md) — архитектура монорепы, правило «куда класть новый код», сценарии расширения (пп. 6.1–6.12), подводные камни, принятые решения.
- [docs/avalonpad-navigation-panel.md](docs/avalonpad-navigation-panel.md) — панель навигации вкладки-браузера: слот `NavigationPanel`, стандартная и кастомная панель (сценарии с примерами), контракт биндингов, `IsNavigationPanelVisible`.
- [docs/avalonpad-property-attributes.md](docs/avalonpad-property-attributes.md) — семейство атрибутов `System.ComponentModel` и контракт панели «Свойства» (`[Browsable]`, `[ReadOnly]`, `[DisplayName]`, `[Description]`, `[Category]`).
- [docs/code-review.md](docs/code-review.md) — аудит кода (26.11.2026) с последующими статусами пунктов.

---

*README актуализирован по состоянию ветки `sandbox-state` на 17.12.2026 (меню приложений — виртуальные `Append*`; панель навигации AdamPad — своя разметка в слоте, «Справка» → «О программе»); все описания сверены с фактическим кодом репозитория. Стиль согласован с `docs/architecture.md`.*
