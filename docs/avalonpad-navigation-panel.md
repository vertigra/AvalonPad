# Панель навигации вкладки-браузера: слот `NavigationPanel`

Дока по кастомизации панели навигации вкладки-браузера: как устроен слот в базовом
`BrowserView` (Shell), когда хватает стандартной панели, когда подставлять свою
разметку и как управляется видимость. Все примеры сверены с фактическим кодом ветки
`sandbox-state` (`BrowserView.xaml(.cs)`, `BaseBrowserViewModel.cs`,
`AdamPadBrowserView.xaml(.cs)`, `BrowserViewModel.cs`, `MainViewModel.OpenBrowserTab`).
Смежные разделы: `docs/architecture.md` — пп. 6.7 (наследник VM + собственный вид),
6.8 (мост — transient-сервис DI), 6.11 (слот и `IsNavigationPanelVisible`),
6.12 (базовый тип абстрактный); `docs/avalonpad-property-attributes.md` — атрибуты,
которые читает панель «Свойства».

## 1. Как устроено: `NavPresenter`, слот и стандартная панель

`BrowserView` (`AvalonPad.Shell/Views/BrowserView.xaml`) — UserControl из двух строк
Grid: сверху — слот панели навигации, снизу — `WebView2`. Панель — **слот**:
`NavPresenter` показывает контент свойства-слота `NavigationPanel` вида, а при
пустом слоте (`null`) видна стандартная панель — статический элемент дерева вида,
DataTrigger управляет только её `Visibility`.

```xml
<!-- AvalonPad.Shell/Views/BrowserView.xaml (выдержка) -->
<Grid Grid.Row="0"
      Visibility="{Binding IsNavigationPanelVisible, Converter={StaticResource BoolToVis}}">

    <!-- Панель приложения: контент слота NavigationPanel -->
    <ContentPresenter x:Name="NavPresenter"
                      Content="{Binding NavigationPanel, ElementName=Root}" />

    <!-- Стандартная панель Shell: видна только при пустом слоте -->
    <Border Background="#F0F0F0" Padding="4">
        <Border.Style>
            <Style TargetType="Border">
                <Setter Property="Visibility" Value="Collapsed" />
                <Style.Triggers>
                    <DataTrigger Binding="{Binding NavigationPanel, ElementName=Root}" Value="{x:Null}">
                        <Setter Property="Visibility" Value="Visible" />
                    </DataTrigger>
                </Style.Triggers>
            </Style>
        </Border.Style>
        <!-- кнопки ← → ⌂ ↻ × ↗ и адресная строка — см. BrowserView.xaml -->
    </Border>
</Grid>

<wv2:WebView2 x:Name="WebView" Grid.Row="1" />
```

Свойство-слот — обычный DependencyProperty типа `object`:

```csharp
// AvalonPad.Shell/Views/BrowserView.xaml.cs (выдержка)
public static readonly DependencyProperty NavigationPanelProperty =
    DependencyProperty.Register(
        nameof(NavigationPanel),
        typeof(object),
        typeof(BrowserView),
        new PropertyMetadata(null));

public object? NavigationPanel
{
    get => GetValue(NavigationPanelProperty);
    set => SetValue(NavigationPanelProperty, value);
}
```

Разделение ответственности — три независимых решения:

| Решение | Кто принимает | Чем |
|---|---|---|
| Содержимое панели | приложение | слот `NavigationPanel` (XAML или код) |
| Видимость панели | VM вкладки | `IsNavigationPanelVisible` (§5) |
| Веб-контрол | Shell | `WebView2` внутри `BrowserView`, мост `BrowserNavigator` (п. 6.8 architecture.md) |

Детали, которые важно знать:

- Стандартная панель — статический элемент дерева `BrowserView` (не ресурс):
  один экземпляр на вкладку, контент ничем не подменяется; триггер переключает
  только видимость (почему так — §6, п. 3).
- Видимость навешена на внешний `Grid` слота, а не на контент — поэтому
  `IsNavigationPanelVisible` прячет панель **целиком**: и стандартную, и
  подставленную приложением.
- Code-behind `BrowserView` про панель ничего не знает — один обработчик `Loaded`:
  находит мост у VM (`vm.Navigator`) и привязывает его к контролу (`Attach` +
  `InitializeAsync`).

## 2. Контракт биндингов: что видит панель

DataContext панели — VM вкладки (наследник `BaseBrowserViewModel`): контент слота
наследует DataContext вида, стандартная панель биндится туда же. У стандартной
панели и у своей разметки — один и тот же набор биндингов.

Команды (`RelayCommand`, CommunityToolkit.Mvvm):

| Команда | Действие | Доступность (CanExecute) |
|---|---|---|
| `GoCommand` | переход на `AddressText`; ввод без схемы дополняется `https://` | всегда |
| `GoHomeCommand` | переход на `StartUrl` вкладки | всегда |
| `GoBackCommand` | назад по истории | `CanGoBack` |
| `GoForwardCommand` | вперёд по истории | `CanGoForward` |
| `ReloadCommand` | перезагрузка | всегда |
| `StopCommand` | остановить загрузку | `IsLoading` |
| `OpenExternalCommand` | открыть `CurrentUrl` в системном браузере | всегда |

Свойства VM, которые полезны в разметке панели:

| Свойство | Тип | Смысл |
|---|---|---|
| `AddressText` | string | содержимое адресной строки (то, что пользователь видит и правит) |
| `CurrentUrl` | string | фактический адрес (пишется мостом, ловит и SPA-переходы) |
| `IsLoading` | bool | идёт загрузка страницы |
| `CanGoBack` / `CanGoForward` | bool | доступность истории назад/вперёд |
| `IsNavigationPanelVisible` | bool | видимость слота (§5) |

Образец адресной строки (стоит повторять в своей разметке): `TextBox` с
`UpdateSourceTrigger=PropertyChanged` и `KeyBinding` `Enter → GoCommand` — как
в стандартной панели.

До привязки контрола (`Loaded` ещё не был) команды навигации моста — безопасные
no-op: панель можно строить, не опасаясь порядка инициализации.

## 3. Сценарий A — стандартная панель (пустой слот)

Если разметка дефолта устраивает, приложение просто **не заполняет слот**:

```xml
<!-- AdamPad/Views/AdamPadBrowserView.xaml — минимальный вариант -->
<UserControl x:Class="AdamPad.Views.AdamPadBrowserView"
             xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
             xmlns:shellviews="clr-namespace:AvalonPad.Shell.Views;assembly=AvalonPad.Shell">

    <shellviews:BrowserView/>
</UserControl>
```

Что получает приложение:

- полный набор команд и адресная строка — биндинги стандартной панели идут на
  VM вкладки-наследника, ничего донастраивать не нужно;
- свой экземпляр панели на каждую вкладку (панель — элемент дерева `BrowserView`);
- переключение видимости через `IsNavigationPanelVisible` — то же, что и у
  кастомной панели;
- нулевой code-behind: мост приходит в конструктор VM от DI, привязку к контролу
  делает `Loaded` базового вида (пп. 6.7–6.8 architecture.md).

Частая ошибка — namespace: `BrowserView` живёт в `AvalonPad.Shell.Views`
(в корне `AvalonPad.Shell` его нет); префикс объявляйте как
`clr-namespace:AvalonPad.Shell.Views;assembly=AvalonPad.Shell`.

Обёртка-UserControl (`AdamPadBrowserView`) при этом сохраняется: DataTemplate
в `App.xaml` указывает на неё, и у приложения остаётся точка расширения — когда
понадобится своя панель, контент добавляется в эту же обёртку. Обратный переход
(из кастомной панели к стандартной) — просто убрать содержимое слота.

## 4. Сценарий B — своя панель в слоте

Слот принимает любой `object`; на практике — разметка WPF через синтаксис
property element. До упрощения 16.12.2026 так была устроена панель
`AdamPadBrowserView` (её разметка совпадала с дефолтом); после упрощения
обёртка пустая — сценарий A. Пример с дополнением приложения —
индикатор загрузки на `IsLoading`:

```xml
<shellviews:BrowserView>
    <shellviews:BrowserView.NavigationPanel>
        <!-- DataContext здесь — BrowserViewModel: биндинги те же, что у дефолта -->
        <Border Background="#F0F0F0" Padding="4">
            <DockPanel LastChildFill="True">
                <StackPanel DockPanel.Dock="Left" Orientation="Horizontal">
                    <Button Command="{Binding GoBackCommand}" Content="←" Width="28" Margin="0,0,2,0" ToolTip="Назад" />
                    <Button Command="{Binding GoForwardCommand}" Content="→" Width="28" Margin="0,0,2,0" ToolTip="Вперёд" />
                    <Button Command="{Binding GoHomeCommand}" Content="⌂" Width="28" Margin="0,0,2,0" ToolTip="Домашняя страница" />
                    <Button Command="{Binding ReloadCommand}" Content="↻" Width="28" Margin="0,0,2,0" ToolTip="Обновить" />
                    <Button Command="{Binding StopCommand}" Content="×" Width="28" Margin="0,0,6,0" ToolTip="Остановить" />
                </StackPanel>

                <!-- Дополнение приложения: индикатор загрузки -->
                <TextBlock DockPanel.Dock="Left"
                           Text="⌛"
                           Visibility="{Binding IsLoading, Converter={StaticResource BoolToVis}}"
                           VerticalAlignment="Center" Margin="0,0,6,0"
                           ToolTip="Идёт загрузка" />

                <Button DockPanel.Dock="Right"
                        Command="{Binding OpenExternalCommand}"
                        Content="↗" Width="28" Margin="6,0,0,0"
                        ToolTip="Открыть во внешнем браузере" />

                <TextBox Text="{Binding AddressText, UpdateSourceTrigger=PropertyChanged}"
                         VerticalContentAlignment="Center">
                    <TextBox.InputBindings>
                        <KeyBinding Key="Enter" Command="{Binding GoCommand}" />
                    </TextBox.InputBindings>
                </TextBox>
            </DockPanel>
        </Border>
    </shellviews:BrowserView.NavigationPanel>
</shellviews:BrowserView>
```

Правила сценария B:

- DataContext панели — VM вкладки. Предметные кнопки — команды наследника VM
  (добавьте `[RelayCommand]` в `BrowserViewModel` и биндьте как обычно),
  не code-behind вида.
- Слот — `object`: заполнить можно и из code-behind (`view.NavigationPanel = ...`),
  и поменять в рантайме — `NavPresenter` обновится; если слот снова станет `null`,
  DataTrigger вернёт стандартную панель.
- Слот не оборачивает контент ни во что: фон, отступы — забота контента.
- Конвертер для `Visibility` на bool объявляйте у себя (в `App.xaml` или ресурсах
  панели): `BooleanToVisibilityConverter` дефолтной панели — внутренний ресурс
  `BrowserView`, наружу не виден:

```xml
<BooleanToVisibilityConverter x:Key="BoolToVis" />
```

## 5. Видимость панели: `IsNavigationPanelVisible`

Свойство `BaseBrowserViewModel`, по умолчанию `true`, помечено `[Browsable(true)]` —
работает двумя способами:

1. **Панель «Свойства»**: у активной вкладки-браузера виден флажок
   `IsNavigationPanelVisible` — видимость переключается пользователем без кода
   (контракт атрибутов — `docs/avalonpad-property-attributes.md`).
2. **Код приложения**: скрыть панель осознанно — например, для служебной
   вкладки, открываемой программно и не рассчитанной на UI:

```csharp
// AdamPad/ViewModels/MainViewModel.cs, OpenBrowserTab (выдержка)
BrowserViewModel doc = mDocumentsFactory.Create<BrowserViewModel>();
doc.IsNavigationPanelVisible = false;
```

По умолчанию вкладка открывается **с панелью**: `OpenBrowserTab` AdamPad больше
не ставит `false` принудительно (раньше каждая новая вкладка из меню открывалась
без панели — из-за этого флажок в «Свойствах» выглядел неуправляющим; убрано
16.12.2026, коммит `96de3d9`). Флажок `IsNavigationPanelVisible` у новой вкладки
включён, снятие скрывает панель — в обе стороны.

Нюанс: видимость **не персистится**. `workspace.json` хранит только общие поля
вкладки и её `IPersistableDocument`-состояние (у браузера — URL в поле `Content`),
поэтому после перезапуска вкладка восстанавливается с панелью (дефолт `true`),
даже если при закрытии панель была скрыта. Если потребуется сохранять — добавить
поле в `SaveState`/`LoadState` наследника.

## 6. Ограничения и подводные камни

1. **Дефолтную панель расширить нельзя.** Стандартная панель — внутренняя
   разметка `BrowserView` (не экспортируется): достать и дополнить её из
   приложения нельзя. Два
   варианта — пустой слот (дефолт целиком) или своя разметка в слоте целиком;
   «дефолт + одна своя кнопка» не собрать.
2. **Namespace вида** — `AvalonPad.Shell.Views` (см. §3).
3. **Не подменяйте контент триггер-сеттером со `StaticResource` на элемент
   `x:Shared="False"`.** Именно так стандартная панель подставлялась до
   16.12.2026 — и это давало два реальных дефекта: «дикие» тормоза при
   перетаскивании окна (отложенная ресурс-ссылка пересоздавала панель при
   переоценках стиля; A/B-проверка: с панелью в слоте — плавно, с пустым
   слотом — подвисания) и невозврат панели после Collapsed→Visible —
   в слоте оказывался `null` базового сеттера. Слот переработан: панель —
   статический элемент дерева, триггер управляет только `Visibility`.
   Общее правило остаётся: панель stateless — AvalonDock может пересоздать
   вид целиком (floating, перенос вкладки), VM при этом сохраняется
   (п. 6.8 architecture.md).
4. **Скрывайте панель через VM, а не через `Visibility` контента.**
   `IsNavigationPanelVisible` — единый источник правды: его видит и панель
   «Свойства», и он одинаково прячет дефолт и кастом.
5. **Слоту нужен контент с DataContext.** Контент слота наследует DataContext
   вида автоматически; если задаёте панель из кода отдельным элементом с
   собственным DataContext — не забудьте про VM вкладки, иначе команды молча
   не сработают.

## 7. Чек-лист: подключить вкладку браузера приложению

1. **Наследник VM** (базовый тип абстрактный, п. 6.12 — напрямую не создаётся):
   политика приложения в конструкторе, образец — `BrowserViewModel` (подписка на
   `OpenInNewTabRequested`).
2. **DI** (`App.xaml.cs` приложения): `AddTransient<BrowserViewModel>()` +
   `AddTransient<IBrowserNavigator, BrowserNavigator>()` — мост выдаётся
   контейнером вместе с VM.
3. **Каталог документов**: регистрация фабрики по `Type.FullName` (восстановление
   workspace; сохранённое имя базового типа маппится на наследника).
4. **DataTemplate** в `App.xaml`: `BrowserViewModel → AdamPadBrowserView`.
5. **Вид-обёртка**: `<shellviews:BrowserView/>` (сценарий A) или со своей панелью
   в слоте (сценарий B). Code-behind не нужен.
6. **Создание вкладки** — только через `IDocumentCatalog.Create<T>()`: `new`
   документа запрещён (п. 6.4 architecture.md).

## 8. Шпаргалка

| Задача | Решение |
|---|---|
| Стандартная панель | пустой слот: `<shellviews:BrowserView/>` |
| Своя разметка панели | property element `BrowserView.NavigationPanel` |
| Скрыть/показать панель вкладки | `vm.IsNavigationPanelVisible = false/true` (или флажок в панели «Свойства») |
| Своя кнопка/индикатор в панели | сценарий B + команда/свойство наследника VM |
| Дефолтная панель + своя кнопка | нельзя: дефолт — внутренняя разметка BrowserView; скопируйте разметку в свой слот |
| Вернуть стандартную панель | очистить слот (`NavigationPanel` → `null`) |
| Вкладка без панели при открытии | `doc.IsNavigationPanelVisible = false` после `Create<T>()` |

---

*Составлено: 16.12.2026. Обновлено: 16.12.2026 — §5 синхронизирован с кодом:
принудительное скрытие панели в `OpenBrowserTab` убрано (коммит `96de3d9`);
§1, §3, §6 — слот переработан: стандартная панель — статический элемент дерева
вместо ресурса `x:Shared="False"` в триггер-сеттере (устранены тормоза при
перетаскивании окна и невозврат панели после скрытия). Все положения и примеры
сверены с фактическим кодом ветки `sandbox-state`: `BrowserView.xaml(.cs)`,
`BaseBrowserViewModel.cs`, `AdamPadBrowserView.xaml(.cs)`, `BrowserViewModel.cs`,
`MainViewModel.cs` (AdamPad). Стиль согласован с `docs/architecture.md`.*
