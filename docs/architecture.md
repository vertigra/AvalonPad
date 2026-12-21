# Архитектура: AvalonPad как база, AdamPad и WindowPad как приложения

> Составлено: 26 ноября 2026. Обновлено: 18 декабря 2026 (откреплённые окна DockingManager — полноценные окна Windows: кнопка в панели задач, заголовок следует за активной вкладкой (в т.ч. добавленной в окно после открепления), «Свернуть», разворачивание в пределах монитора, WindowLifecycleService, п. 9; меню приложений — виртуальные Append* с точкой сборки в конструкторе базы, п. 4; панель навигации AdamPad — своя разметка в слоте, обёртка переименована, пп. 6.7/6.11, дока — docs/avalonpad-navigation-panel.md; собственные MainView/MainViewModel
> приложений, IAppModule удалён — шаг 6; базовый документ-браузер в Shell — шаг 6.1;
> фабрика документов и панель «Свойства» для активного документа — шаг 6.4;
> расширение панели «Свойства» наследником приложения — шаг 6.5;
> вкладка браузера AdamPad: наследник VM и собственный вид — шаг 6.7;
> мост WebView2 — transient-сервис DI — шаг 6.8;
> read-only bool в панели «Свойства» — заблокированный флажок
> (`BooleanReadOnly`) — шаг 6.9;
> категории в панели «Свойства» — заголовки групп (`[Category]`,
> GroupStyle), «пустая» категория в конец — шаг 6.10;
> README переписан под структуру base/apps — шаг 5).
> Отправная точка: `master` с пятью проектами в решении (клоны AdamPad/WindowPad добавлены из src/AvalonPad).
> Стиль документа согласован с `docs/code-review.md`.

---

## 1. Задача

Вести два производных приложения — **AdamPad** (приложение к роботу) и **WindowPad**
(приложение к БД и окнам) — на общей базе AvalonPad без веток и без дублирования
общего кода.

Сформулированное правило: *изменения, нужные обоим приложениям, делаются в базе;
изменения под конкретный проект — в его приложении (WinExe/Core).* Структура ниже делает это правило
механическим: границей между «базой» и «проектом» становится не ветка, а граница
сборки.

## 2. Целевая структура

```
src/
  base/
    AvalonPad.Core/                ← сервисы и контракты базы (как есть)
    AvalonPad.Core.AvalonDock/     ← каркас докинга (как есть)
    AvalonPad.Shell/               ← WPF-каркас: BaseMainViewModel, DockingArea, базовые документы (браузер), панель «Свойства», общие VM/View
  apps/
    AdamPad/
      AdamPad.Core/                ← сервисы робота: протокол, модели, хранилище
      AdamPad/                     ← WinExe: App.xaml, MainView, MainViewModel, свои Views/VM
    WindowPad/
      WindowPad.Core/              ← сервисы БД: DbContext, ORM-репозитории
      WindowPad/                   ← WinExe: App.xaml, MainView, MainViewModel, свои Views/VM
```

Физическая раскладка `base/`/`apps/` — косметика, выполняется последним шагом
(правка путей в `.slnx`, namespaces не трогаются).

## 3. Диаграмма зависимостей (строгая версия — принята)

```
AdamPad (WinExe) ──→ AdamPad.Core ──┐
                                    ├──→ AvalonPad.Core ──→ AvalonPad.Core.AvalonDock ──→ NuGet
WindowPad (WinExe) ─→ WindowPad.Core ┘        ↑
AdamPad (WinExe) ──→ AvalonPad.Shell ─────────┘
WindowPad (WinExe) ─↗
```

Текущее состояние (до миграции): вертикаль `AvalonPad → AvalonPad.Core →
AvalonPad.Core.AvalonDock` — та же, Shell появится в процессе.

### Жёсткие правила

1. **`AvalonPad.Core.AvalonDock` — вершина пирамиды.** Только NuGet
   (`Dirkster.AvalonDock`, `CommunityToolkit.Mvvm`, `Microsoft.Extensions.Logging.Abstractions`),
   внутренних ссылок нет. *(уже так)*
2. **`AvalonPad.Core` → `AvalonPad.Core.AvalonDock`.** *(уже так)*
3. **`AvalonPad.Shell` → `AvalonPad.Core`.** Сборочных ссылок на приложения нет, и типы приложений Shell в компиляции не видит. Контент приложений Shell получает через **наследование**: у каждого приложения свой `MainViewModel : BaseMainViewModel` (WinExe) и своё окно `Views/MainView` с `<shellviews:DockingArea/>`; сопоставление ViewModel → View объявляется в `App.xaml` приложения (DataTemplates).
   Направление знаний: **ссылки компиляции — вниз, данные — вверх.** Shell не обязан знать приложения — приложения наследуют Shell и используют его готовым.
4. **`AdamPad.Core` / `WindowPad.Core` → только `AvalonPad.Core`.**
   Ссылки на Shell у домена нет и не появится: всё, что нужно домену
   (`SettingsService`, `AppPathService`, базовые контракты), приходит транзитивно
   через `AvalonPad.Core`. Типы AvalonDock тоже текут транзитивно — их
   использование в app-Core запрещено конвенцией (см. п. 5).
5. **Сервисы не знают UI.** Сервису из app-Core нельзя импортировать
   `AvalonDock.*`, `AvalonPad.Shell.*` и дёргать `MainViewModel`/`PersistenceService`
   напрямую. Событие «открой документ» передаётся через `WeakReferenceMessenger`
   (образец в проекте: `OpenSettingsMessage`); VM в WinExe подписывается и
   вызывает сервис оболочки.
6. **WinExe — только клей.** `App.xaml.cs` с DI-регистрацией, `MainViewModel : BaseMainViewModel`, `Views/MainView`, свои документы/панели. Вся логика — в соседнем `*.Core`. VM при этом живут в
   WinExe (опираются на `AvalonDocumentViewModel`/`AvalonToolViewModel`); если
   логика VM распухает — её доменную часть выносить в `*.Core`, VM остаётся
   тонкой обёрткой.
7. **Приложения не видят друг друга.** AdamPad никогда не ссылается на WindowPad
   и наоборот. Пакеты (WebView2, ORM и т.п.) ставятся только в csproj того
   проекта, где используется.
8. **Никаких ссылок «вверх» из базы в приложения. Нарушение направления — самое
   дорогое, что может случиться со схемой.**

## 4. Контракт приложения

Оболочка не знает содержимое приложений — и не потребляет никакого интерфейса:
**контракт — это наследование.** Каждое приложение владеет своими
`MainViewModel : BaseMainViewModel` и `Views/MainView` (Window), Shell даёт им
готовую базу (шаг 6):

```csharp
// AvalonPad.Shell (выдержка) — база, которую наследует приложение
public abstract partial class BaseMainViewModel : ObservableObject, IWindowLifecycleAware
{
    protected BaseMainViewModel(IToolboxService, IThemeService, IDockWindowService,
        IPersistenceService, ILogService<BaseMainViewModel>, IMessenger);

    public abstract string AppTitle { get; }          // задаёт приложение
    protected void RegisterTools(params Type[] vmTypes);   // панели приложения

    protected virtual void BuildAppMenuItems();        // точка сборки меню — конструктор базы
    protected virtual void AppendStandardFileItems(ObservableCollection<MenuItemViewModel>);   // Сохранить/Закрыть/---/Выход
    protected virtual void AppendStandardThemesItems(ObservableCollection<MenuItemViewModel>); // подменю «Темы»
    protected virtual void AppendStandardToolsItems(ObservableCollection<MenuItemViewModel>);  // пусто по умолчанию
    protected virtual void AppendStandardHelpItems(ObservableCollection<MenuItemViewModel>);   // пусто по умолчанию

    // готовое: Documents, ActiveDocument, Anchorables,
    // FileMenuItems / ToolsMenuItems / ThemesMenuItems / HelpMenuItems,
    // SaveFileCommand, CloseDocumentCommand, OpenSettingsCommand,
    // ExitCommand, SetThemeCommand, OnWindowLoaded/Closed → PersistenceService
}
```

- Наследник в WinExe задаёт `AppTitle` и регистрирует панели (`RegisterTools`).
  Меню собирается в конструкторе базы (`BuildAppMenuItems` → четыре `Append*`,
  17.12.2026): приложение наполняет коллекции своими пунктами в
  переопределениях `Append*` (разделитель — `MenuItemViewModel.Separator()`)
  и вызывает base-метод с той же коллекцией. Ограничение вызова из
  конструктора базы: переопределениям доступны коллекции меню и ленивые
  команды `[RelayCommand]`, но не поля, назначаемые в конструкторе наследника.
- Окно `Views/MainView.xaml`: своё меню (биндинг на коллекции VM,
  стиль `ShellMenuItemStyle` из `Themes/ShellStyles.xaml` Shell) + одна строка
  `<shellviews:DockingArea/>` — DockingManager, стартовый layout и темы живут
  в Shell, не дублируются. Code-behind окна: DataContext из DI и
  `lifecycle.Attach(this, DockArea.Manager)`.
- Почему IAppModule удалён: он был нужен только потому, что главное окно и VM
  жили в Shell — Shell «вытягивал» из приложения данные через DI, не видя его
  типов. Как только окна и VM переехали в приложения, направление знаний
  развернулось естественно: приложение компилируется со Shell и может вызывать
  всё напрямую. DI-контракт стал лишним звеном (плюс две записи-обёртки
  `ToolRegistration`/`MenuRegistration` и подписка по строке `ParentHeader`).
  Если когда-нибудь появится настоящая внешняя плагинность (сборки,
  не входящие в решение) — тогда и вернётся осознанный контракт-интерфейс.
- Документы — через каталог `IDocumentCatalog` (шаг 2а): знание о типах живёт
  в приложении, Shell видит только `AvalonDocumentViewModel`. Обобщённая
  `IDocumentViewModelFactory` не потребовалась.
- Команда приложения открывает документ напрямую через Shell-сервис
  `IDockWindowService.OpenDocument(...)`: сохранение в workspace и
  восстановление работают для любого типа одинаково (тип записан как
  `typeof(X).FullName` в `WorkspaceDocument`).
- `MainViewModel` приложения регистрируется в DI и разрешается в `OnStartup`
  **до** восстановления workspace — иначе каталог документов пуст в момент
  restore.

## 5. Куда класть новый код — проверка перед коммитом

| Вопрос | Ответ | Куда |
|---|---|---|
| Нужно хотя бы одному приложению? | да | WinExe того приложения или его Core — по слою |
| Нужно обоим сейчас или скоро? | да | Shell: `BaseMainViewModel`, `DockingArea`, сервисы, общие VM/View (или перенос из WinExe позже) |
| Базовый тип документа/панели без предметных знаний (браузер и т.п.)? | да | Shell: VM + View + пакет; приложение подключает DataTemplate, каталог и пункт меню (сценарий 6.1) |
| Меняет поведение окон/докинга? | да | `AvalonPad.Core` / `AvalonPad.Core.AvalonDock` |
| Хочется положить сервис с `using System.Windows`? | сигнал | не тот проект: UI-зависимости — в WinExe/Shell |

Промежуточный тест, когда сомнительно: **содержит ли класс ссылку на чужую
предметную область?** Нет — можно в базу; есть — только в свой WinExe/Core. Ошибка
места дешева: перенос файла без правки зависимостей.

## 6. Типовые сценарии

### 6.1. Базовый тип документа в Shell (пример: окно браузера; выполнено 01.12)

Концепция уточнена: **базовые типы документов — переиспользуемые, без знания о
предметной области приложений — живут в Shell** (окно браузера, приветственная
страница и т.п.), и приложение берёт их готовыми, когда они нужны. Сервисы
предметной области (БД, протокол робота) в Shell не попадают — границей остаётся
тест из п. 5: «содержит ли класс ссылку на чужую предметную область?».

Shell (сам тип, переиспользуемый):

1. `AvalonPad.Shell/ViewModels/BaseBrowserViewModel.cs` — наследник
   `AvalonDocumentViewModel` + `IPersistableDocument`: URL вкладки сохраняется
   в workspace.json (поле `Content`) и восстанавливается при запуске;
   адресная строка, история навигации, «во внешний браузер», событие
   `OpenInNewTabRequested` для ссылок `target="_blank"`. Управление
   веб-контролом — через мост `IBrowserNavigator`, поэтому VM не знает про
   WebView2.
2. `AvalonPad.Shell/Views/BrowserView.xaml(.cs)` — UserControl с WebView2;
   команды VM → контрол и события контрола → VM — в сервисе-мосте
   `BrowserNavigator` (шаг 6.8), code-behind только привязывает мост
   к своему контролу в `Loaded`.
3. Пакет `Microsoft.Web.WebView2` — в `AvalonPad.Shell.csproj`: базовому типу
   нужен контрол, но не сервисы. Пакет — только SDK-обёртка (WPF-контрол и
   типы `Microsoft.Web.WebView2.*`); сам движок рендеринга в приложение не
   входит — его даёт системный Evergreen Runtime (см. п. 8).

Приложение, которому браузер нужен (AdamPad):

1. `App.xaml` — DataTemplate `BaseBrowserViewModel → BrowserView`
   (знание о виде документа — по-прежнему на стороне приложения, данные — вверх).
2. `Services/DocumentCatalog` — регистрация типа для восстановления вкладок
   из workspace.json; `App.xaml.cs` — `AddTransient<BaseBrowserViewModel>()`.
3. `ViewModels/MainViewModel` — пункт «Файл → Новая вкладка браузера»,
   подписка на `OpenInNewTabRequested` (ссылки `target="_blank"` → новая
   вкладка), своя стартовая страница — `doc.HomeUrl = ...` при создании.
   Документ создаётся фабрикой каталога —
   `mDocumentCatalog.Create<BaseBrowserViewModel>()`, без `new` (п. 6.4).
   Позже AdamPad завёл собственный наследник вкладки — п. 6.7; с 15.12
   базовый тип абстрактный (п. 6.12) и напрямую не создаётся: сохранённое
   имя базового типа в workspace.json старых версий каталог восстанавливает
   наследником.

WindowPad не менялся: базовый тип доступен обоим приложениям, но никому не
навязан. Предметные документы (EditorTabViewModel) остаются в приложениях;
если такой станет общим — сценарий 6.3.

### 6.2. ORM в одном приложении (пример: WindowPad)

Пакет ORM — только в `WindowPad.csproj`; DbContext и репозитории — в
`WindowPad.Core`; регистрация — в `WindowPad/App.xaml.cs`. Собственные данные
приложения (строки подключения и т.п.) — в собственной области
`%AppData%/WindowPad/` через `IAppPathService`, без засорения общего
`appsettings.json`.

### 6.3. Документ вырос из проектного в базовое

1. Файлы VM и View переезжают из `apps/<Имя>/` в Shell (namespaces не трогать —
   код продолжит компилироваться).
2. Регистрация каталога `IDocumentCatalog` добавляется в приложение,
   где документ остался (или в Shell, если документ стал общим).
3. NuGet-пакет переезжает в csproj Shell.

### 6.4. Фабрика документов и панель «Свойства» (выполнено 01.12)

**Фабрика — единая точка создания документов.** Оба способа появления
документа идут через один сервис `IDocumentCatalog` (реализация —
`DocumentCatalog` приложения):

- восстановление вкладок из workspace.json — `Create(имя типа)` (регистрация
  фабрик по `Type.FullName`, как раньше);
- создание новой вкладки кодом приложения — `Create<TDocument>()`: внутри
  `GetRequiredService<T>()`, тип должен быть зарегистрирован в DI
  (transient). `new` документа в коде приложения запрещён — обход DI теряет
  зависимости конструктора и рассинхронизирует два пути создания.
  Специализированные фабрики (`IEditorTabViewModelFactory` с
  `CreateNew`/`CreateFromFile`) создают через тот же каталог и только
  настраивают созданный экземпляр: заголовок, содержимое, загрузка файла.

**Панель «Свойства» показывает свойства активного документа — любого типа.**
`PropertiesToolboxViewModel` (Shell, singleton) следит за `ActiveDocument`
через `IDockWindowService` и строит таблицу через отражение:

- показываются публичные свойства «простых» типов: строки, числа, bool,
  перечисления, DateTime/TimeSpan/Guid (и nullable-варианты); сервисы,
  команды, коллекции и интерфейсы в панель не попадают;
- что скрыть и что запретить к правке, решает сам документ стандартными
  атрибутами System.ComponentModel: `[Browsable(false)]`, `[ReadOnly(true)]`,
  `[DisplayName]`, `[Description]` (подсказка), `[Category]` (заголовок
  группы, «пустая» категория — в конец, п. 6.10);
- правимые: строки и числа (TextBox, коммит при потере фокуса), bool
  (CheckBox); запись идёт через `PropertyInfo` и поднимает
  PropertyChanged — все виды документа реагируют как на обычное изменение
  (правка `Content` в панели моментально меняет текст в редакторе);
- read-only bool (`[ReadOnly(true)]`, нет сеттера или вычисляемая строка
  с typeName «bool») — заблокированный флажок `EditorKind.BooleanReadOnly`
  (шаг 6.9): состояние видно с первого взгляда, правка исключена
  (`IsEnabled=false`, биндинг `Mode=OneWay`); остальные read-only значения —
  текст;
- значения живые: при каждом PropertyChanged документа панель перечитывает
  их (Url, CanGoBack, IsLoading браузера, IsModified редактора);
  некорректный ввод (буквы в числе) игнорируется, отображение откатывается.

Панель работает в обоих приложениях без изменений в приложениях: пункт
«Панели → Свойства» подключён ещё до этого шага, а переключение вкладок
редактора и браузера автоматически меняет содержимое панели.

### 6.5. Расширение панели «Свойства» наследником приложения (выполнено 01.12)

Отражение покрывает свойства документа, но приложению может понадобиться
показать то, чего у документа как свойства нет: счётчики текста, агрегаты,
константы. Для этого в базовой панели есть точка расширения, а приложение
подключает свой наследник — как и с документами: базовый механизм в Shell,
предметные строки в приложении.

**В Shell (база, без предметных знаний):**

- `PropertiesToolboxViewModel.BuildPropertyRows` — `protected virtual`:
  база добавляет строки отражения; наследник вызывает базу и добавляет свои
  строки поверх через `Properties.Add`;
- `PropertyItemViewModel(имя, делегат значения, имя типа)` — второй
  конструктор для вычисляемой строки без привязки к свойству объекта:
  всегда «только чтение», значение пересчитывается при каждом
  PropertyChanged активного документа (тот же живой цикл, что у строк
  отражения).

**В AdamPad (пример подключения):**

- `AdamPadPropertiesToolboxViewModel : PropertiesToolboxViewModel` —
  переопределяет `BuildPropertyRows`, вызывает базу и добавляет строку
  «Приложение» (константа для любого типа документа); счётчики
  «Символов»/«Слов»/«Строк» позже переехали из строк таблицы в слот
  разметки — см. п. 6.6 (`DocumentStatsViewModel`);
- DI: синглтон наследника вместо базовой панели (WindowPad по-прежнему
  использует базовую — выбор за приложением);
- вид — отдельный уровень расширения, вынесен в п. 6.6: сначала общий
  `PropertiesToolView`, затем у приложения свой вид; ContentId наследуется
  от базы, поэтому сохранённые layout/workspace продолжают подхватывать
  панель без изменений.

### 6.6. Разметка панели «Свойства»: переопределение вида и слот дополнения (выполнено 01.12)

П. 6.5 оставил вид панели общим с Shell. Разметка — отдельный уровень
расширения, VM при этом одна и та же (биндинги совпадают), поэтому есть два
механизма разной силы:

**Полное переопределение (override).** Вид панели — это просто DataTemplate
по типу VM в App.xaml: приложение кладёт рядом свой UserControl и меняет
ссылку шаблона. В AdamPad `AdamPadPropertiesToolboxViewModel` указывает на
`AdamPadPropertiesToolView` — своя шапка с меткой приложения, свои строки с
разделителями, свободный доступ ко всем биндингам VM (`SelectedObjectName`,
`HasDocument`, `Properties`, `ExtensionContent`). Shell не затрагивается;
вернуть базовую разметку = одна строка в App.xaml. Наследовать сам
UserControl Shell через `x:Class` не имеет смысла: Content базовой разметки
при этом всё равно заменяется целиком — DataTemplate делает то же самое
проще (см. п. 8 про наследование WPF-контролов).

**Дополнение без наследования вида (слот).** Базовая панель и вид
AdamPadPropertiesToolView отводят место под контент приложения:
`PropertiesToolboxViewModel.ExtensionContent` (object) + `ContentPresenter`
в разметке — без управления видимостью: пустой ContentPresenter ничего не
рисует и не занимает места (Row Auto), отступы — забота контента.
Наследник VM подставляет туда
свою VM (`ExtensionContent = documentStats`), рендер — обычный DataTemplate
приложения по её типу. Пример: `DocumentStatsViewModel` (символы/слова/строки
активного редактора, живёт синглтоном и сам следит за ActiveDocument) —
счётчики переехали из строк таблицы в футер: таблица снова показывает
только свойства документа, а предметная сводка живёт отдельным блоком и
выглядит как захочет приложение.

Там же скрыто дублирование контента: `[Browsable(false)]` на
`EditorTabViewModel.Content` — содержимое текста больше не попадает в
таблицу свойств (панель уважает стандартные атрибуты
`System.ComponentModel`, см. `IsDisplayable`).

### 6.7. Вкладка браузера AdamPad: наследник VM и собственный вид (выполнено 02.12)

Браузер — базовый тип Shell (п. 6.1), но вкладке приложения нужна своя
политика (что делать с `target="_blank"`) и своя разметка. Схема — та же,
что у панели «Свойства» (пп. 6.5–6.6): база в Shell, наследник VM и вид —
в приложении.

**В Shell (без предметных знаний):**

- `Services/BrowserNavigator.cs` — мост WebView2 ↔ VM, вынесенный из
  code-behind `BrowserView` в отдельный класс: реализует `IBrowserNavigator`
  (команды VM → контрол) и транслирует события контрола в VM (заголовок
  страницы, адрес, состояние навигации, `target="_blank"`). Операции
  навигации защищены try/catch с structured-логированием (`LoggerMessage`,
  `ILogger<BrowserNavigator>`). Предметных знаний
  в мосте нет, поэтому он может жить в базе; собственный вид браузера
  приложения переиспользует его вместо копирования ~130 строк (шаг 6.7),
  а с шага 6.8 мост — transient-сервис DI.
- `BrowserView.xaml(.cs)` — панель навигации — слот: приложение подставляет
  свою разметку через свойство `NavigationPanel` (см. AdamPadBrowserView,
  п. 6.7); при пустом слоте видна стандартная панель — статический элемент
  дерева вида, триггер на null `NavigationPanel` управляет только её
  `Visibility` (раньше панель подставлялась из ресурса `x:Shared="False"`
  триггер-сеттером — давала тормоза при перетаскивании окна и невозврат
  панели после скрытия; переработано 16.12.2026). Видимостью слота управляет
  VM вкладки — `BaseBrowserViewModel.IsNavigationPanelVisible` (п. 6.11).
  Code-behind находит мост у VM (`vm.Navigator`) и в `Loaded` привязывает
  его к своему контролу (`Attach`) и инициализирует (`InitializeAsync`).

**В AdamPad:**

- `BrowserViewModel : BaseBrowserViewModel` — политика
  приложения внутри наследника: подписка на собственное событие
  `OpenInNewTabRequested` в конструкторе — ссылка `target="_blank"`
  открывается новой вкладкой того же типа через каталог (`Create<T>()`,
  без `new`). Подписка в конструкторе работает и для вкладок,
  восстановленных из workspace.json (раньше подписку ставил только
  MainViewModel — у восстановленных вкладок `target="_blank"` не открывал
  ничего). Запрошенный адрес записывается и в `StartUrl`, и в `CurrentUrl`:
  `BeginNavigation` ведёт на непустой `CurrentUrl`, поэтому вкладка сразу идёт
  на запрошенную страницу, а не на стартовую базового типа.
- `AdamPad/Views/BrowserView` (до 17.12.2026 — `AdamPadBrowserView`) —
  обёртка над базовым BrowserView Shell со своей панелью навигации:
  слот `NavigationPanel` заполнен — сценарий B из
  docs/avalonpad-navigation-panel.md (§4): разметка совпадает со
  стандартной панелью, дополнение приложения — индикатор загрузки на
  `IsLoading`; свой конвертер видимости объявлен в ресурсах панели
  (внутренний `BoolToVis` Shell наружу не виден). Shell сам прячет
  стандартную панель при заполненном слоте (DataTrigger на null
  `NavigationPanel`), видимостью строки целиком управляет VM —
  `IsNavigationPanelVisible` (п. 6.11); вернуть стандартную панель —
  очистить слот (сценарий A). Хардкод `#F0F0F0` вернулся вместе со своей
  разметкой — часть п. 4.3 code-review.md, до переработки тем. Мост —
  общий сервис Shell; привязку к контролу выполняет code-behind базового
  BrowserView в его `Loaded` — собственный code-behind виду не нужен.
- DI/каталог: `AddTransient<BrowserViewModel>()` + фабрика
  в `DocumentsFactory` по `FullName` наследника. Регистрация базового типа
  в DI удалена: базовый тип абстрактный (п. 6.12) и напрямую не создаётся.
  Вкладки из workspace.json старых версий, сохранённые с именем базового
  типа, каталог восстанавливает наследником `BrowserViewModel` —
  тот же принцип совместимости, что с ContentId у панели (п. 6.5).
- `MainViewModel.OpenBrowserTab` — создаёт наследника через каталог;
  подписка на `OpenInNewTabRequested` из MainViewModel удалена (переехала
  в наследник), при заданном url выставляются `StartUrl` и `CurrentUrl`;
  вкладка из меню открывается с панелью навигации (принудительное скрытие
  убрано 16.12.2026, коммит `96de3d9`; видимость переключает флажок
  в панели «Свойства», п. 6.11). Рядом — `OpenHelpTab`: служебная вкладка
  «О программе» (README проекта), панель скрыта принудительно
  (`doc.IsNavigationPanelVisible = false` — осознанный приём из §5 доки
  по панели); пункт «Справка → О программе» и возвращённый в «Файл»
  пункт «Новая вкладка браузера» — 17.12.2026 (без пункта заполненному
  слоту негде показаться).

### 6.8. Мост вида ↔ VM — transient-сервис DI (выполнено 02.12)

Шаг 6.7 оставил мосту ручное связывание: вид сам делал
`new WebView2Navigator(WebView)`, сам подставлял VM при смене DataContext,
а мост в ответ писал себя в VM (`Navigator = this`) — с оговоркой «если
события уже подписаны». Три места знали о порядке инициализации, хотя знать
его должен один. Переделано по той же логике, что документы (п. 6.4): если
объект — часть пары «VM + вид», его создаёт контейнер, а не потребитель.

**Правило.** Мост, привязанный к контролу конкретного вида, но нужный VM
(команды, события), — transient-сервис DI: контейнер создаёт мост вместе
с VM, конструктор VM принимает его параметром и сразу подставляет себя
(`SetViewModel`), вид находит мост у VM и только привязывает к своему
контролу.

- `WebView2Navigator` переехал из `Views` в `AvalonPad.Shell.Services` и
  получил беспараметрический конструктор; `AddTransient<WebView2Navigator>()`
  — в `App.xaml.cs` приложения, рядом с документами.
- `BrowserDocumentViewModel(WebView2Navigator navigator)`: мост приходит
  параметром и связывается с VM сразу (`Navigator` — теперь
  `{ get; }`, без обратных записей извне); пара «VM ↔ мост» связана
  с рождения и живёт и умирает вместе. Обратная запись `Navigator = this`
  и обработчик `DataContextChanged` в видах удалены за ненадобностью.
- Вид (`BrowserView`, `AdamPadBrowserView`) — один обработчик `Loaded`:
  `vm.Navigator is WebView2Navigator navigator` → `Attach(WebView)` +
  `InitializeAsync()`. При пересоздании вида AvalonDock мост остаётся при
  VM, `Attach` получает новый контрол и перезапускает подписку на события;
  VM при этом сохраняется.
- До `Attach` контрол не привязан: команды `IBrowserNavigator` — безопасные
  no-op (guards в мосте), вкладка не падает; `HasNavigator` в CanExecute
  команд стал не нужен.

Схема одинакова для базового вида и наследников приложения: наследнику VM
мост достаётся автоматически через `base(navigator)`, собственный вид
приложения просто находит его у VM — новым view-мостам (редактор, плеер)
достаточно повторить этот шаблон.

11.12 класс моста переименован: `WebView2Navigator` → `BrowserNavigator`
(имя больше не привязано к конкретному контролу), а регистрация в DI
сведена к интерфейсу: `AddTransient<IBrowserNavigator, BrowserNavigator>()`.
Имена в исторических пунктах выше сохранены как были на момент шага.

### 6.9. Панель «Свойства»: read-only bool — заблокированный флажок (выполнено 03.12)

`PropertyEditorKind` сворачивал все неправимые строки в один вид `ReadOnly`,
и read-only bool браузера (`CanGoForward`, `IsLoading`) рисовался текстом
«True»/«False» — флажок терялся, хотя соседний правимый bool (`CanGoBack`)
показывал CheckBox. Добавлен вид `BooleanReadOnly`: тип значения теперь
определяет вид строки и без права правки.

- логика в `PropertyItemViewModel`: bool (в т.ч. bool?) → `Boolean`, если
  правится, и `BooleanReadOnly`, если нет; вычисляемая строка (конструктор
  от делегата) тоже смотрит на typeName — «bool»/«bool?» дают
  `BooleanReadOnly`;
- вид строки: флажок виден (состояние заметно с первого взгляда), но
  `IsEnabled=false` и биндинг `Mode=OneWay` — правка исключена на двух
  уровнях; setter `BoolValue` дополнительно защищён `TryWrite` (запись
  при `IsEditable=false` запрещена, отображение откатывается);
- разметка: триггер `BooleanReadOnly` добавлен в базовый
  `PropertiesToolView.xaml` и в собственный `AdamPadPropertiesToolView.xaml`
  (у него копия разметки); WindowPad использует базовый вид — попал
  автоматически.

### 6.10. Панель «Свойства»: категории — заголовки групп (выполнено 03.12)

`[Category]` раньше работал только как сортировка: строки одной категории
шли подряд, но сама группировка в панели не рисовалась. Теперь категория —
визуальная группа: разметка строит по `PropertyItemViewModel.Category`
группы с заголовками (GroupStyle + CollectionViewSource), а порядок групп
и строк задаёт сортировка в `BuildPropertyRows`.

- порядок в `BuildPropertyRows` (Shell): именованные категории
  ([Category]) — по алфавиту сверху (`OrdinalIgnoreCase`), затем
  «пустая» категория (нет атрибута или пустая строка) — в конец;
  внутри категории — по `[DisplayName]`/имени. Раньше null-ключ
  сортировки ставил строки без категории наверх — теперь ранг (0 —
  именованная, 1 — «пустая») ставится отдельным ключом сортировки;
- группировка в разметке: `CollectionViewSource` с
  `PropertyGroupDescription` по `Category` — порядок групп следует
  порядку строк (группа создаётся при первом появлении); сортировка
  в разметке не дублируется — только группировка;
- заголовок группы — `GroupStyle.HeaderTemplate`: жирный текст — имя
  категории; у «пустой» категории заголовок сворачивается (DataTrigger
  по пустому `Name`) — строки видны, полосы нет;
- вычисляемые строки — новый необязательный параметр
  `PropertyItemViewModel(имя, делегат, тип, category = "")`: без него
  строка попадает в «пустую» категорию (в конец списка);
- разметка обновлена в обоих видах: базовый `PropertiesToolView.xaml`
  (Shell) и собственный `AdamPadPropertiesToolView.xaml` (копия
  разметки, п. 6.6); VM одна — контракт биндингов не изменился,
  строка свойств в панели по-прежнему `Properties`.

### 6.11. BrowserView: слот панели навигации, видимость слота, переименования (выполнено 11.12)

Панель навигации BrowserView стала **слотом**: приложение подставляет свою
разметку через свойство `NavigationPanel` (DependencyProperty вида), при
пустом слоте видна стандартная панель — статический элемент дерева вида,
триггер на null `NavigationPanel` управляет только её `Visibility`
(изначально слот подставлял панель из ресурса `x:Shared="False"`
триггер-сеттером — механизм давал тормоза при перетаскивании окна и
невозврат панели после скрытия; переработано 16.12.2026). Видимостью слота
управляет VM вкладки —
`BaseBrowserViewModel.IsNavigationPanelVisible` (`[Browsable(true)]`: свойство
видно и в панели «Свойства»; биндинг `Visibility` внешнего Grid слота → VM
через `BooleanToVisibilityConverter`). Свойство прячет панель **целиком** —
включая кастомную панель, подставленную приложением. Вкладки браузера из меню
открываются с панелью; скрытие — флажком в панели «Свойства» или кодом
(см. `docs/avalonpad-navigation-panel.md`).

Разбор кастомизации панели с примерами (сценарии «пустой слот» и «своя разметка
в слоте», контракт биндингов, ограничения) вынесен в отдельный документ —
`docs/avalonpad-navigation-panel.md`.

Следствия и сопутствующие правки:

- Обёртка вкладки браузера AdamPad (`AdamPad/Views/BrowserView`, до
  17.12.2026 — `AdamPadBrowserView`): 16.12.2026 была пустой — стандартная
  панель Shell (сценарий A), с 17.12.2026 слот заполнен своей разметкой —
  сценарий B (пп. 6.7, docs/avalonpad-navigation-panel.md). Свой
  code-behind виду не нужен — мост к контролу привязывает `Loaded`
  базового BrowserView; обратный переход (пустой слот — сценарий A) —
  очистить содержимое слота.
- Инфраструктурные свойства браузера скрыты из панели «Свойства»:
  `[Browsable(false)]` на `StartUrl`, `CurrentUrl`, `AddressText`,
  `CanGoBack`, `CanGoForward`, `IsLoading` (вместо `[ReadOnly(true)]`) —
  и `[Browsable(false)]` на `FilePath` редактора.
- Переименования (имена больше не утекают деталями реализации и
  принадлежностью к приложению; паттерн базовых классов — `Base*`):
  `AdamPadBrowserDocumentViewModel` → `BrowserViewModel`,
  `MainViewModelBase` → `BaseMainViewModel`,
  `WebView2Navigator` → `BrowserNavigator` (см. аддендум в п. 6.8).
  Регистрация моста в DI — по интерфейсу:
  `AddTransient<IBrowserNavigator, BrowserNavigator>()`.
- Мост логирует через source-generator `[LoggerMessage]` (EventId 100–102):
  операции навигации защищены try/catch, инициализация логирует версию
  Runtime; раньше исключения навигации молча глотались.
- Из `AvalonPad.Core.AvalonDock` удалён байт-в-байт дубль
  `BaseDocumentViewModel` (класс остаётся в `AvalonPad.Core`, namespace тот же
  `AvalonPad.Core.ViewModels` — дубль в двух сборках давал неоднозначность
  типа для наследников).

### 6.12. Базовый тип браузера — abstract (выполнено 15.12)

`BaseBrowserViewModel` стал абстрактным: базовый документ — не вкладка, а
каркас, который без наследника приложения неполноценен. Пока DI регистрировал
базовый тип, `Create<BaseBrowserViewModel>()` компилировался и работал: вкладка
рендерилась базовым `BrowserView` (точное совпадение DataTemplate) — без слота
`NavigationPanel` приложения и без политики `target="_blank"` наследника,
а управление видимостью панели через «Свойства» вело себя некорректно.

Теперь базовый тип невозможно использовать без переопределения:

- класс `abstract`, конструктор `protected` — `new BaseBrowserViewModel()`
  не компилируется;
- `DocumentsFactory.Create<TDocument>()` отклоняет абстрактные типы
  (`InvalidOperationException` с пояснением «определите и создайте наследника
  приложения») — ошибка сразу в точке вызова, а не странное поведение вкладки;
- регистрация `AddTransient<BaseBrowserViewModel>()` удалена: контейнер
  физически не может выдать экземпляр базового типа;
- совместимость workspace.json сохранена: сохранённое имя базового типа
  каталог маппит на наследника — вкладки старых версий восстанавливаются
  полноценным `BrowserViewModel`, у них работают и рендер со слотом, и
  политика `target="_blank"`;
- DataTemplate `BaseBrowserViewModel → BrowserView` удалён из App.xaml:
  экземпляров базового типа больше не бывает, у каждого конкретного типа
  документа — свой шаблон (знание о виде — по-прежнему на стороне приложения).

## 7. План миграции

Каждый шаг — отдельный рабочий коммит (сборка не рвётся).

1. **Shell создаётся, дубликаты убираются.** Библиотека `AvalonPad.Shell`
   (`UseWPF`); перенести из App-слоя всё, что не знает про содержимое
   приложения: `WindowLifecycleService`, `Messages`, `Extensions`,
   `Converters`, `SettingsViewModel/View`, `Output/Properties`.
   `PersistenceService` — НЕ на этом шаге: он ссылается на `EditorTabViewModel`
   (содержимое приложения) и переезжает на шаге 2 вместе с выделением
   каталога документов. Namespaces сохранить как есть (`AvalonPad.Services`
   и т.п.) — тогда код компилируется без правок; в XAML добавляются префиксы
   `shellvm`/`shellviews` с `assembly=AvalonPad.Shell` для переезжающих типов
   (DataTemplates в App.xaml, конвертеры в MainWindow.xaml).
2. **Контракт и параметризация.** Шаг разделён на два подшага:
   - **2а (выполнен):** `PersistenceService` переезжает в Shell; знание о
     конкретных документах заменяется каталогом `IDocumentCatalog` +
     `IPersistableDocument` (контракт — в `Core.AvalonDock`, реализация — в
     приложении, регистрация — в `DocumentCatalog`).
   - **2б (выполнен):** `IAppModule` в `AvalonPad.Core`; редакторные команды
     (New/Open) вырезаются из `MainViewModel` в модуль (`AvalonPadModule`);
     «Сохранить»/«Закрыть» остаются в Shell — они работают с любым документом;
     меню «Файл»/«Панели инструментов» — из `MenuItems` модуля, «Настройки» и
     подменю «Темы» — статические в Shell; панели — из `Tools`;
     `MainViewModel` и `MainWindow` переезжают в Shell.
3. **Приложения схлопываются (выполнено, шаги 3а–3в).** AdamPad/WindowPad:
   `App.xaml(.cs)` + модуль + свои документы/панели; созданы пустые
   `AdamPad.Core` / `WindowPad.Core` (csproj + ссылка на `AvalonPad.Core`);
   настройки разделены (п. 7.4).
4. **`src/AvalonPad` удалён (выполнено).** Оба приложения собраны и
   поведенчески равны прототипу — эталон больше не нужен; история живёт в git.
5. **Косметика:** раскладка `base/`/`apps/`, актуализация README (раскладка
   выполнена 01.12; README переписан 02.12 — снято замечание
   `docs/code-review.md`, п. 6).
6. **Собственные MainView/MainViewModel приложений (выполнено, 01.12).**
   - Shell: `MainViewModel` → `MainViewModelBase` (abstract, без `IAppModule`);
     DockingManager/стили вынесены из `MainWindow.xaml` в
     `<shellviews:DockingArea/>`; стиль меню — `Themes/ShellStyles.xaml`;
     `MenuItemViewModel` обрёл `CommandParameter` и `IsChecked` (подменю «Темы»
     строится в VM, конвертер `ThemeNameToBoolConverter` удалён).
   - AdamPad/WindowPad: свои `Views/MainView.xaml` + `ViewModels/MainViewModel`
     (наследник базы); команды из модулей переехали в VM; `AdamPadModule`/
     `WindowPadModule` удалены; `App.xaml(.cs)` регистрирует свои VM/View и
     подключает `ShellStyles.xaml`.
   - `IAppModule`/`ToolRegistration`/`MenuRegistration` (AvalonPad.Core)
     удалены — см. п. 4.
7. **Базовые типы документов в Shell (выполнено, 01.12).** Сценарий 6.1
   выполнен по уточнённой концепции: Shell получил переиспользуемый
   документ-браузер (`BrowserDocumentViewModel` + `BrowserView` + пакет
   WebView2), AdamPad подключил его (DataTemplate, каталог, пункт меню,
   новые вкладки из `target="_blank"`). Сервисы приложений (БД и т.п.)
   в Shell не переносятся — правило п. 5.

## 8. Подводные камни

- **Generic-наследование WPF не использовать:** `x:Class` не умеет наследовать
  `Window<T>`/`UserControl<T>`. Параметризация — наследование VM (`BaseMainViewModel`),
  композирование View (`DockingArea`) и DataTemplates.
- **Порядок DI:** `MainViewModel` приложения разрешается до restore workspace
  (в `OnStartup` до показа окна; панели регистрируются в его конструкторе) —
  иначе каталог документов пуст в момент restore.
- **AppSettings — базовый класс:** наследование и разделение настроек —
  п. 7.4.
- **ContentId** уникальны внутри приложения; layout-файлы у приложений свои
  (`%AppData%/AdamPad`, `%AppData%/WindowPad` — AppPathService берёт имя из
  сборки).
- **WebView2 пересоздаётся вместе с видом.** Если AvalonDock пересоздаёт
  ContentPresenter (floating, перенос панели), вид вкладки (BrowserView или
  собственный вид приложения) создаётся заново и
  страница перезагружается: `BeginNavigation` не переходит, если контрол уже на
  нужном URL, но состояние формы/скролла теряется. Мост при этом остаётся при
  VM (п. 6.8): `Attach` нового контрола перезапускает подписку на события.
  Для вкладки браузера это
  допустимо; если станет проблемой — решать пулом контролов/кэшем на уровне VM.
- **Evergreen Runtime.** NuGet-пакет `Microsoft.Web.WebView2` — только
  SDK-обёртка; движок рендеринга в приложение не входит. Его даёт
  **WebView2 Runtime (Evergreen)** — системный компонент Windows,
  обновляемый автоматически через Windows Update («evergreen» = всегда
  свежая версия Chromium; ставится вместе с Edge, на Windows 10/11 обычно
  уже установлен). Проверка: «Параметры → Приложения → Установленные
  приложения» → «Microsoft Edge WebView2 Runtime». Если раннтайма нет,
  `EnsureCoreWebView2Async` бросает исключение — мост `BrowserNavigator`
  перехватывает его: вкладка остаётся пустой, приложение не падает. Установщик Runtime
  скачивается с официальной страницы Microsoft WebView2 (в csproj ничего
  менять не нужно). Режим Fixed Version (собственная копия раннтайма рядом
  с exe, сотни МБ, для полностью автономных поставок) — не наш случай,
  оставляем Evergreen.
- **Пользовательские данные WebView2** по умолчанию пишутся в папку рядом с exe
  (`<App>.exe.WebView2`). Если захочется перенести в `%AppData%/<App>` —
  `CoreWebView2Environment` с `UserDataFolder` при `EnsureCoreWebView2Async`
  (Shell знает папку приложения через `IAppPathService`).
- **Панель «Свойства» — отражение, не «магия».** Свойство VM сложного типа
  (сервис, команда, коллекция) в панель само не попадает — показываются
  только простые типы. Правка — прямая запись свойства через PropertyInfo,
  она обходит команды VM: свойства, запись в которые сама по себе ничего не
  делает (Url браузера — переход выполняет адресная строка вкладки), либо
  управляются оболочкой (ContentId, IsActive, IsModified), помечаются
  `[ReadOnly(true)]`.
- **Не переименовывать namespaces на старте миграции** — нулевой дифф по
  потребителям; переименование — отдельное решение, не частью переезда.
  Итог: Shell переименован отдельным коммитом 27.11 (`AvalonPad.Shell.*` —
  одна сборка — свои namespaces, нет двойных имён с приложением);
  `src/AvalonPad` удалён (шаг 4); клоны уже на
  `AdamPad.*`/`WindowPad.*` (заданы при создании). Побочный эффект:
  workspace.json со старым именем SettingsViewModel восстановится без этой
  вкладки — каталог (шаг 2а) пропустит неизвестный тип с предупреждением.

### 7.4. Настройки по приложениям (выполнено на шаге 3в)

Решено: у каждого приложения — свой класс настроек, наследующий общий.
Существующий код почти готов, нужны три правки:

1. `AppSettings` (AvalonPad.Core) — снять `sealed`; оставить в нём только
   общие секции: тема, окно (Width/Height/IsMaximized), логи (путь, лимиты,
   шаблон, уровни). Поля `EditorFont*` временно остаются здесь (клоны пока
   содержат редактор); при расхождении приложений — переехать в настройки
   приложения, где останется редактор.
2. `SettingsService`: принимать экземпляр в конструкторе
   (`SettingsService(AppSettings current, IAppPathService paths)`) вместо
   `Current { get; } = new()`; отражение `typeof(AppSettings)` заменить на
   `Current.GetType()` в Load и Save — производные свойства подхватятся
   автоматически, контракт сериализации не меняется (JSON per-app уже в
   `%AppData%/<имя сборки>/`).
3. DI (в каждом приложении) — экземпляр создаётся в конструкторе `App()`
   до построения хоста, потому что логгеру нужны уровни из `Load()`:

   ```csharp
   AdamPadSettings settings = new();
   SettingsService settingsService = new(settings, appPathService);

   services.AddSingleton<AdamPadSettings>(settings);
   services.AddSingleton<ISettingsService>(settingsService);
   ```

   Сервисы робота инжектят `AdamPadSettings` напрямую — это тот же инстанс,
   что и за `ISettingsService.Current`. Обобщённый `SettingsService<T>` не
   нужен: Shell работает с интерфейсом через базовый тип, а резолв по
   интерфейсу с несколькими экземплярами был бы головной болью.

   Классы `AdamPadSettings`/`WindowPadSettings` живут в новых пустых
   `AdamPad.Core`/`WindowPad.Core` (csproj + ссылка на `AvalonPad.Core`),
   namespace `{App}.Core.Models`.

Фиксация из ревью §3.1 (`TryAdd`) выполнена отдельным шагом 3а.

## 9. Принятые решения и открытые вопросы

Принято:
- Монорепа вместо веток (27.11 дисциплина «сливаем базу в ветки» отклонена как
  merge hell).
- Строгая версия зависимостей: app-Core → `AvalonPad.Core`; Shell остаётся
  выше домена. Ссылка `app-Core → Shell` не добавляется; если появится законный
  кейс — изменить правило осознанно.
- Shell не ссылается на приложения и не знает их типы в компиляции: контент
  приходит через наследование (`BaseMainViewModel`, `DockingArea`) и
  DataTemplates в App.xaml приложения. Ссылки — вниз, данные — вверх.
  IAppModule (DI-контракт Shell→приложение) удалён 01.12 как лишнее звено —
  см. п. 4.
- Настройки: общее в `AppSettings` (Core), специфичное — в классах
  `<App>Settings : AppSettings` в app-Core; `SettingsService` принимает
  экземпляр и отражается по `Current.GetType()`. Выполнено на шаге 3в
  (п. 7.4).
- Открытие документов — через сервис оболочки, не напрямую из домена.
- Создание документов — только через `IDocumentCatalog`: восстановление
  workspace — `Create(имя типа)`, код приложения — `Create<T>()` (DI).
  `new` документа в коде приложения запрещён; специализированные фабрики
  (редактор) только настраивают созданный экземпляр (01.12, п. 6.4).
- Базовые типы документов без предметных знаний (браузер) — в Shell, вместе с
  необходимым пакетом в csproj Shell (WebView2); сервисы приложений (БД и т.п.)
  в Shell не переносятся. Приложение подключает тип само: DataTemplate,
  каталог документов, пункт меню (01.12, сценарий 6.1). Приложение может
  завести свой наследник вкладки: политика — в наследнике VM (подписка на
  `OpenInNewTabRequested` в конструкторе), разметка — собственный вид,
  мост WebView2 — общий transient-сервис `BrowserNavigator` Shell; базовый
  тип абстрактный (15.12, п. 6.12): имя базового типа в workspace.json
  старых версий каталог восстанавливает наследником (02.12,
  пп. 6.7–6.8).
- Мосты вида ↔ VM, нужные VM-командам, — transient-сервисы DI: контейнер
  выдаёт мост вместе с VM (параметр ctor), вид привязывает мост к своему
  контролу в `Loaded`; ручное `new` моста в code-behind и обратная запись
  в VM не применяются (02.12, п. 6.8).
- `OutputTool`/`PropertiesTool` — в Shell; PropertiesTool показывает
  свойства активного документа любого типа (01.12, п. 6.4). Приложение может
  расширить панель своим наследником: `BuildPropertyRows` (virtual) +
  вычисляемые строки — пример `AdamPadPropertiesToolboxViewModel`
  (01.12, п. 6.5). Если панель окажется специфичной — переехать в WinExe
  конкретного приложения.
- Откреплённые (floating) окна DockingManager настроены как полноценные окна
  Windows (`WindowLifecycleService`, `ConfigureFloatingWindow` — идемпотентна,
  оба пути создания: событие `LayoutFloatingWindowControlCreated` при
  перетаскивании — окно приходит до `Show()`, и контрольный проход по
  `Application.Current.Windows` после загрузки/замены layout — этот путь
  события не поднимает). AvalonDock v5 создаёт их «служебными»:
  `ShowInTaskbar=false`, owned-«ребёнком» главного окна
  (`OwnedByDockingManagerWindow=true`), `AllowMinimize=false`, с пустым
  `Window.Title` (заголовок виден только внутри шаблона темы) и без кнопки
  «Свернуть» — в шаблоне темы VS2013 только Maximize/Restore/Close.
  Конфигурация: `ShowInTaskbar=true`; `OwnedByDockingManagerWindow=false` —
  у owned-окна Windows держит кнопку панели задач на мониторе главного окна
  (на двух мониторах кнопка не переезжает за откреплённым окном), без
  ownership — следует за окном; `AllowMinimize=true` (иначе AvalonDock
  возвращает свёрнутое окно в Normal); `Title` = заголовок активной/выбранной
  вкладки (динамическая подписка `TrackContentTitle`: реагирует на
  `IsActive`/`IsSelected`/`Title` содержимого и пересинхронизирует состав
  подписок по `LayoutRoot.Updated` и `PropertyChanged "ActiveContent"` на
  `LayoutRoot` — вкладка, перетащенная в окно после открепления,
  отслеживается наравне с исходными; при переключении активной вкладки
  главного окна заголовок остаётся на видимой вкладке самого окна); кнопка «Свернуть»
  (`SystemCommands.MinimizeWindowCommand`) вставляется в header шаблона перед
  `PART_PinMaximize`. Разворачивание окна («Развернуть» в header) ограничено
  рабочей областью монитора, на котором окно находится: хук `WM_GETMINMAXINFO`
  (`ConfigureFloatingWindow`) ставит `ptMaxSize` = размер рабочей области, а
  `ptMaxPosition` = смещение рабочей области от начала координат монитора
  (`rcWork − rcMonitor`) — по документации `MINMAXINFO` эти поля описываются
  в системе координат основного монитора, и window manager переносит их на
  монитор максимизации; абсолютные экранные координаты в `ptMaxPosition`
  удваивали смещение монитора и уводили развёрнутое окно целиком за экран
  (исправлено коммитом `d623149` — «окно становится прозрачным и его не
  видно» на втором мониторе). WPF разворачивает chrome-окно в «рабочая
  область + невидимая рамка» (контент уходит за края монитора; у темы VS2013
  `GlassFrameThickness="0"` — окна рисуются без рамки DWM, выступ виден).
  Побочные эффекты осознанные: главное окно сворачивается
  независимо, откреплённое может уйти под него; выход
  (`ShutdownMode="OnMainWindowClose"`) закрывает откреплённые. Отдельные окна
  панелей («Вид → Окно», `DetachAnchorableToWindow`) показывают кнопку в
  taskbar сами — их поведение не трогается (18.12.2026).

Открыто:
- Название общей библиотеки: `AvalonPad.Shell` — рабочее; окончательное имя
  закрепить при создании проекта.
- Механика команд меню: решена — `MenuItemViewModel` (Shell) в коллекциях
  `FileMenuItems`/`ToolsMenuItems`/`ThemesMenuItems`/`HelpMenuItems` базовой VM
  (HelpMenuItems — 17.12.2026); разделитель — `MenuItemViewModel.Separator()`;
  `MenuRegistration`/`ParentHeader` удалены (шаг 6).

---

*Документ отражает договорённость от 26.11.2026; обновлён 03.12.2026 (шаг 6 —
собственные MainView/MainViewModel приложений, IAppModule удалён; шаг 6.1 —
базовый документ-браузер в Shell; шаг 6.4 — фабрика документов
`IDocumentCatalog.Create<T>()` и панель «Свойства» для активного документа;
шаг 6.5 — расширение панели «Свойства» наследником приложения;
шаг 6.7 — вкладка браузера AdamPad: наследник VM и собственный вид,
мост `WebView2Navigator` вынесен в Shell; шаг 6.8 — мост — transient-сервис
DI, вид привязывает контрол; шаг 6.9 — read-only bool в панели «Свойства» —
заблокированный флажок (`BooleanReadOnly`); шаг 6.10 — категории в панели
«Свойства» — заголовки групп, «пустая» категория в конец; шаг 5 — README
актуализирован под структуру base/apps; 11.12.2026 — п. 6.11: слот панели
навигации BrowserView и `IsNavigationPanelVisible`, переименования
(`BrowserViewModel`, `BaseMainViewModel`, `BrowserNavigator`),
structured-логирование моста, удалён дубль `BaseDocumentViewModel`;
15.12.2026 — п. 6.12: `BaseBrowserViewModel` — abstract, прямой запрет
использования базового типа (new/Create/DI), workspace.json старых версий
восстанавливается наследником `BrowserViewModel`;
16.12.2026 — добавлен docs/avalonpad-navigation-panel.md — разбор кастомизации
панели навигации вкладки-браузера; слот NavigationPanel переработан
(стандартная панель — элемент дерева вместо `x:Shared="False"` в
триггер-сеттере — устранены тормоза при перетаскивании окна и невозврат
панели после скрытия; AdamPadBrowserView — пустая обёртка, дубль разметки
панели убран).
17.12.2026 — меню приложений пересобрано на виртуальные `Append*` с точкой
сборки `BuildAppMenuItems` в конструкторе базы (п. 4; коммит `21ae99b`, сборка
WindowPad починена в `c09a541`); в «Справка» добавлено «О программе»
(`OpenHelpTab` — служебная вкладка со скрытой панелью); «Новая вкладка
браузера» возвращена в «Файл»; панель навигации AdamPad — своя разметка
в слоте (сценарий B), обёртка переименована `AdamPadBrowserView` →
`AdamPad/Views/BrowserView` (пп. 6.7, 6.11).
18.12.2026 — откреплённые (floating) окна DockingManager показываются в
панели задач Windows: `WindowLifecycleService` включает `ShowInTaskbar` через
`LayoutFloatingWindowControlCreated` (перетаскивание) и контрольный проход по
окнам приложения после загрузки layout (п. 9; коммит `e8c01e3`); в тот же день,
по итогам проверки на двух мониторах, окна настроены как полноценные окна
Windows — снят ownership главного окна (кнопка панели задач следует за окном
по мониторам), `Title` = заголовок активной вкладки, `AllowMinimize` и кнопка
«Свернуть» в header шаблона темы (п. 9; коммит `c1bf420`); по итогам второй
проверки — заголовок окна в панели задач следует за переключением активной
вкладки в откреплённом окне (реакция на IsActive содержимого), а
разворачивание окна ограничено рабочей областью монитора хуком
`WM_GETMINMAXINFO` (п. 9; коммит `6e82599`); по итогам третьей проверки —
разворачивание на втором мониторе уводило окно целиком за экран («окно
становится прозрачным и его не видно», одинаково для панели инструментов
и окна вкладки): `ptMaxPosition` в хуке переведён из абсолютных экранных
координат в координаты монитора (`rcWork − rcMonitor`) по семантике
`MINMAXINFO` (п. 9; коммиты `d623149`, `c4fb9e6`); по итогам четвёртой
проверки — заголовок окна «прилипал» к вкладке открепления, если в окно
позже перетащить ещё одну вкладку (подписка была снимком содержимого на
момент настройки окна; переписана на динамическую — `LayoutRoot.Updated` и
`PropertyChanged "ActiveContent"` на `LayoutRoot`, п. 9; коммит `061b39a`);
по указанию автора баga разворачивания откреплённых панелей инструментов
записана в `docs/code-review.md` (§3.6) как неисправленная — без
код-правок (18.12.2026).
Изменения правил — только осознанные, с правкой этого документа в том же
коммите.*
