using AvalonDock;
using AvalonDock.Controls;
using AvalonDock.Layout;
using AvalonPad.Core.AvalonDock.Services;
using AvalonPad.Core.Services.AvalonDock;
using Microsoft.Windows.Shell;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace AvalonPad.Shell.Services;

/// <summary>
/// Контракт для ViewModel, которая хочет получать уведомления о
/// событиях жизненного цикла окна (Loaded/Closed).
/// </summary>
public interface IWindowLifecycleAware
{
    void OnWindowLoaded(Window window);
    void OnWindowClosed(Window window);
}

/// <summary>
/// Сервис жизненного цикла окна. Подписывается на Loaded/Closed окна
/// и регистрирует DockingManager в IDockingManagerService.
/// Главное окно приложения (Views/MainView) передаёт себя и DockingManager
/// докинг-области в этот сервис — больше никакой логики в code-behind не остаётся.
///
/// Здесь же откреплённые (floating) окна DockingManager настраиваются как
/// полноценные окна Windows. AvalonDock v5 создаёт их «служебными»:
/// ShowInTaskbar=false (кнопки в панели задач нет), OwnedByDockingManagerWindow=true
/// (окно — owned-«ребёнок» главного), AllowMinimize=false, Window.Title пуст
/// (заголовок виден только внутри шаблона темы), а кнопки «Свернуть» в шаблоне
/// темы VS2013 нет вовсе (там только Maximize/Restore/Close). Конфигурация
/// покрывает оба пути создания окна: перетаскивание — событие
/// LayoutFloatingWindowControlCreated (окно приходит до Show()); восстановление
/// сохранённого layout — LayoutChanged с контрольным проходом по окнам
/// приложения (этот путь события не поднимает). Отдельные окна панелей
/// («Вид → Окно», DetachAnchorableToWindow) не трогаются.
/// Кроме того, разворачивание окна ограничивается рабочей областью монитора,
/// на котором окно находится (хук WM_GETMINMAXINFO): WPF разворачивает
/// chrome-окно в «рабочая область + невидимая рамка», контент уходит за
/// края монитора.
/// </summary>
public interface IWindowLifecycleService
{
    /// <summary>Подписать окно на события жизненного цикла.</summary>
    void Attach(Window window, DockingManager dockManager);
}

public sealed class WindowLifecycleService : IWindowLifecycleService
{
    private readonly IDockingManagerService mDockingManagerProvider;

    /// <summary>
    /// Признак «проход по окнам уже запланирован» — coalescing для
    /// OnLayoutChanged: при перетаскивании LayoutChanged поднимается часто,
    /// и без флага каждый вызов ставил бы свой BeginInvoke (десятки проходов).
    /// </summary>
    private bool mLayoutPassScheduled;

    /// <summary>
    /// Признак «окно уже привязано» — защита от повторного Attach:
    /// обработчики Loaded/Closed — локальные функции, снять их снаружи нельзя,
    /// поэтому повторный вызов дублировал бы подписки на dockManager.
    /// </summary>
    private static readonly DependencyProperty IsAttachedProperty =
        DependencyProperty.RegisterAttached("IsAttached", typeof(bool), typeof(WindowLifecycleService),
            new PropertyMetadata(false));

    /// <summary>
    /// DockingManager, к которому привязано окно. Хранится в attached-свойстве,
    /// чтобы OnClosed снял подписки именно с него, даже если
    /// IDockingManagerService.Manager уже сброшен или перезаписан.
    /// </summary>
    private static readonly DependencyProperty DockingManagerProperty =
        DependencyProperty.RegisterAttached("DockingManager", typeof(DockingManager), typeof(WindowLifecycleService),
            new PropertyMetadata(null));

    /// <summary>
    /// Признак «настроено» — защита от повторной настройки одного окна:
    /// конфигурация вызывается и из события создания, и из прохода после LayoutChanged.
    /// </summary>
    private static readonly DependencyProperty IsConfiguredProperty =
        DependencyProperty.RegisterAttached("IsConfigured", typeof(bool), typeof(WindowLifecycleService),
            new PropertyMetadata(false));

    /// <summary>
    /// Словарь стилей откреплённых окон (Themes/FloatingWindowStyle.xaml):
    /// копия ControlTemplate tool-окна темы VS2013, в котором заголовок шапки
    /// видим всегда и показывает Title окна — в том числе после разделения
    /// окна на несколько панелей, когда штатная тема прячет текст шапки
    /// (Visibility=Model.IsSinglePane, Model.SinglePane=null).
    ///
    /// Lazy + try/catch: если XAML отсутствует или сломан, статический
    /// конструктор не должен ронять тип (TypeInitializationException при
    /// первом обращении к WindowLifecycleService). Возвращается пустой
    /// словарь — ConfigureFloatingWindowChrome проверит ключ и оставит
    /// окно со стилем темы (шапка split-окна будет скрыта, но приложение
    /// не упадёт).
    /// </summary>
    private static readonly Lazy<ResourceDictionary> FloatingWindowStyles = new(() =>
    {
        try
        {
            return new ResourceDictionary
            {
                Source = new Uri("pack://application:,,,/AvalonPad.Shell;component/Themes/FloatingWindowStyle.xaml")
            };
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[WindowLifecycle] FloatingWindowStyle.xaml не загружен: {ex}");
            return new ResourceDictionary();
        }
    });

    public WindowLifecycleService(IDockingManagerService managerProvider, IThemeService themeService)
    {
        mDockingManagerProvider = managerProvider;
        themeService.ThemeChanged += OnThemeChanged;
    }

    private void OnThemeChanged(object? sender, EventArgs e)
    {
        if (Application.Current is null || Application.Current.Dispatcher.HasShutdownStarted)
            return;

        Application.Current.Dispatcher.BeginInvoke(new Action(() =>
        {
            if (Application.Current is null || Application.Current.Dispatcher.HasShutdownStarted)
                return;

            foreach (var window in Application.Current.Windows.Cast<Window>().ToList())
                if (window is LayoutFloatingWindowControl floating && floating.IsLoaded)
                {
                    ConfigureFloatingWindowChrome(floating);
                }
        }), DispatcherPriority.ApplicationIdle);
    }

    public void Attach(Window window, DockingManager dockManager)
    {
        if ((bool)window.GetValue(IsAttachedProperty))
            return;

        window.SetValue(IsAttachedProperty, true);
        window.SetValue(DockingManagerProperty, dockManager);

        window.Loaded += OnLoaded;
        window.Closed += OnClosed;

        // Откреплённые окна — настройка как полноценных окон Windows (оба пути
        // создания, см. комментарий интерфейса)
        dockManager.LayoutFloatingWindowControlCreated += OnFloatingWindowControlCreated;
        dockManager.LayoutChanged += OnLayoutChanged;

        void OnLoaded(object? sender, RoutedEventArgs e)
        {
            // Регистрируем DockingManager — теперь сервисы (LayoutSerializer,
            // DockEventBinder) смогут с ним работать.
            mDockingManagerProvider.Manager = dockManager;

            // Если VM реализует IWindowLifecycleAware — уведомляем о загрузке
            if (window.DataContext is IWindowLifecycleAware aware)
                aware.OnWindowLoaded(window);

            // Отписываемся — обработчик нужен только один раз
            window.Loaded -= OnLoaded;
        }

        void OnClosed(object? sender, EventArgs e)
        {
            // Снимаем подписки с того dockManager, с которым привязывались
            // (не с mDockingManagerProvider.Manager — он мог быть сброшен/перезаписан)
            if (window.GetValue(DockingManagerProperty) is DockingManager dm)
            {
                dm.LayoutFloatingWindowControlCreated -= OnFloatingWindowControlCreated;
                dm.LayoutChanged -= OnLayoutChanged;
            }

            if (window.DataContext is IWindowLifecycleAware aware)
                aware.OnWindowClosed(window);

            // Чистим ссылки и сбрасываем флаг — окно может быть переоткрыто
            window.ClearValue(DockingManagerProperty);
            window.SetValue(IsAttachedProperty, false);
            mDockingManagerProvider.Manager = null;
        }
    }

    /// <summary>
    /// Открепление перетаскиванием (вкладка или панель наружу): окно ещё не
    /// показано — настраиваем целиком.
    /// </summary>
    private void OnFloatingWindowControlCreated(object? sender, LayoutFloatingWindowControlCreatedEventArgs e)
        => ConfigureFloatingWindow(e.LayoutFloatingWindowControl);

    /// <summary>
    /// Загрузка/замена layout: floating-окна из сохранённого layout создаются
    /// в DockingManager.CreateViewForModel без события
    /// LayoutFloatingWindowControlCreated. Контрольный проход по окнам
    /// приложения: ApplicationIdle срабатывает позже отложенных Show()
    /// AvalonDock (DispatcherPriority.Send), поэтому все восстановленные окна
    /// к этому моменту уже в Application.Current.Windows.
    /// </summary>
    private void OnLayoutChanged(object? sender, EventArgs e)
    {
        if (mLayoutPassScheduled || Application.Current is null || Application.Current.Dispatcher.HasShutdownStarted)
            return;

        mLayoutPassScheduled = true;

        Application.Current.Dispatcher.BeginInvoke(new Action(() =>
        {
            mLayoutPassScheduled = false;

            if (Application.Current is null || Application.Current.Dispatcher.HasShutdownStarted)
                return;

            // Материализуем коллекцию: окно может закрыться во время прохода,
            // итерация по живому WindowCollection бросит InvalidOperationException.
            foreach (var window in Application.Current.Windows.Cast<Window>().ToList())
                if (window is LayoutFloatingWindowControl floating)
                    ConfigureFloatingWindow(floating);
        }), DispatcherPriority.ApplicationIdle);
    }

    /// <summary>
    /// Настройка откреплённого окна как полноценного окна Windows; идемпотентна.
    ///
    /// - ShowInTaskbar = true — кнопка в панели задач;
    /// - OwnedByDockingManagerWindow = false — окно перестаёт быть owned-«ребёнком»
    ///   главного (LayoutFloatingWindowControl.OnLoaded → UpdateOwnership() снимает
    ///   Owner). У owned-окна Windows держит кнопку панели задач на мониторе
    ///   главного окна: на двух мониторах кнопка не переезжает за окном; без
    ///   ownership кнопка следует за окном. Побочные эффекты осознанные: главное
    ///   окно сворачивается независимо (раньше сворачивание скрывало откреплённые),
    ///   откреплённое может уйти под главное; выход по ShutdownMode
    ///   "OnMainWindowClose" закрывает их вместе с приложением;
    /// - AllowMinimize = true — иначе AvalonDock возвращает свёрнутое окно в Normal
    ///   (LayoutFloatingWindowControl.UpdateMaximizedState);
    /// - Style = AvalonPadFloatingWindowStyle (Themes/FloatingWindowStyle.xaml)
    ///   для tool-окон — копия шаблона темы VS2013, в котором заголовок шапки
    ///   видим всегда и показывает Title окна: после разделения окна на несколько
    ///   панелей штатная тема прячет текст шапки (Visibility=Model.IsSinglePane,
    ///   Model.SinglePane=null) и шапка пустеет. ApplyTemplate — чтобы
    ///   AddMinimizeButton ниже работал уже с новым шаблоном, если окно загружено;
    /// - шапка окна документов: в штатном шаблоне темы её контент (HeaderContent)
    ///   привязан к Model.SinglePane.SelectedContent — после разделения окна на
    ///   несколько панелей он равен null и шапка пустеет; контент перевешивается
    ///   на само окно (см. BindDocumentHeaderToTitle);
    /// - Title = заголовок активной/выбранной вкладки: Window.Title AvalonDock не
    ///   задаёт — в панели задач кнопка была без подписи; динамическая подписка
    ///   на содержимое (TrackContentTitle) держит заголовок актуальным —
    ///   переименование вкладки, адрес страницы, переключение активной вкладки,
    ///   вкладки, добавленные в окно после открепления; отписка — в Closed окна;
    /// - максимизация в пределах монитора: WM_GETMINMAXINFO-хук ставит максимум
    ///   окна в рабочую область монитора, на котором окно находится. WPF
    ///   разворачивает chrome-окно в «рабочая область + невидимая рамка»
    ///   (Window.WmGetMinMaxInfo правит только track-размеры, не
    ///   ptMaxSize/ptMaxPosition), клиентская область chrome-окна — весь
    ///   оконный прямоугольник, поэтому контент развёрнутого окна уходит за
    ///   края монитора; тема VS2013 задаёт GlassFrameThickness="0" — окна
    ///   рисуются без рамки DWM, выступ виден;
    /// - кнопка «Свернуть» в header: в шаблоне темы VS2013 есть только
    ///   Maximize/Restore/Close — AllowMinimize разрешает сворачивание, но не рисует
    ///   кнопку. Кнопка SystemCommands.MinimizeWindowCommand вставляется перед
    ///   PART_PinMaximize (колонка Auto, остальные сдвигаются вправо). Шаблон темы
    ///   не найден (например, после смены темы) — окно остаётся без кнопки,
    ///   сворачивание доступно через меню кнопки панели задач.
    /// </summary>
    private static void ConfigureFloatingWindow(LayoutFloatingWindowControl window)
    {
        if (window is null || (bool)window.GetValue(IsConfiguredProperty))
            return;

        window.SetValue(IsConfiguredProperty, true);

        window.ShowInTaskbar = true;
        window.OwnedByDockingManagerWindow = false;
        window.AllowMinimize = true;

        ConfigureFloatingWindowChrome(window);

        UpdateWindowTitle(window);
        TrackContentTitle(window);
        HookMaximizeBounds(window);
    }

    /// <summary>
    /// Chrome-часть настройки откреплённого окна: Style/template (anchorables),
    /// Content-binding шапки (documents), кнопка «Свернуть». Идемпотентна;
    /// вызывается и при первичной настройке (ConfigureFloatingWindow), и при
    /// смене темы (OnThemeChanged) — тема пересоздаёт ControlTemplate, и правки
    /// (Style, Content-binding, кнопка) теряются.
    ///
    /// - Anchorables (LayoutAnchorableFloatingWindowControl): Style =
    ///   AvalonPadFloatingWindowStyle из FloatingWindowStyle.xaml — копия
    ///   шаблона темы VS2013, в котором заголовок шапки видим всегда и
    ///   показывает Title окна (штатная тема прячет текст шапки при
    ///   Visibility=Model.IsSinglePane, Model.SinglePane=null — после
    ///   разделения окна на панели). ApplyTemplate — чтобы AddMinimizeButton
    ///   ниже работал уже с новым шаблоном, если окно загружено.
    /// - Documents (LayoutDocumentFloatingWindowControl): в штатном шаблоне
    ///   темы контент шапки (HeaderContent) привязан к
    ///   Model.SinglePane.SelectedContent — после разделения окна на панели
    ///   он равен null, шапка пустеет. BindDocumentHeaderToTitle перевешивает
    ///   контент на само окно; DocumentTitleTemplate (TextBlock {Binding Title},
    ///   задан в DockingArea.xaml) рисует Title окна.
    /// - Кнопка «Свернуть»: AddMinimizeButton (идемпотентна — проверяет
    ///   PART_PinMinimize в headerGrid).
    ///
    /// Если style не найден в словаре (XAML отсутствует/сломан) — окно
    /// остаётся со стилем темы, шапка split-окна будет скрыта; логируется
    /// Debug.WriteLine.
    /// </summary>
    private static void ConfigureFloatingWindowChrome(LayoutFloatingWindowControl window)
    {
        if (window is LayoutAnchorableFloatingWindowControl)
        {
            if (FloatingWindowStyles.Value["AvalonPadFloatingWindowStyle"] is Style style)
            {
                window.Style = style;
                window.ApplyTemplate();
            }
            else
            {
                System.Diagnostics.Debug.WriteLine(
                    "[WindowLifecycle] AvalonPadFloatingWindowStyle не найден — шапка split-окна будет скрыта");
            }
        }
        else if (window is LayoutDocumentFloatingWindowControl documentWindow)
        {
            if (window.IsLoaded || window.ApplyTemplate())
                BindDocumentHeaderToTitle(documentWindow);
            else
                window.Loaded += OnDocumentFloatingWindowLoaded;
        }

        if (window.IsLoaded)
            AddMinimizeButton(window);
        else
            window.Loaded += OnFloatingWindowLoaded;
    }

    private static void OnFloatingWindowLoaded(object sender, RoutedEventArgs e)
    {
        var window = (LayoutFloatingWindowControl)sender;
        window.Loaded -= OnFloatingWindowLoaded;
        AddMinimizeButton(window);
    }

    private static void OnDocumentFloatingWindowLoaded(object sender, RoutedEventArgs e)
    {
        var window = (LayoutDocumentFloatingWindowControl)sender;
        window.Loaded -= OnDocumentFloatingWindowLoaded;
        BindDocumentHeaderToTitle(window);
    }

    /// <summary>
    /// Шапка окна документов показывает заголовок активной/выбранной вкладки:
    /// ContentPresenter шапки (HeaderContent) в штатном шаблоне темы привязан
    /// к Model.SinglePane.SelectedContent — после разделения окна на несколько
    /// панелей SinglePane равен null, шапка пустеет. Контент перевешивается на
    /// само окно: шаблон DocumentTitleTemplate (DockingArea.xaml — TextBlock
    /// {Binding Title}) берёт DataContext из Content, у окна Title есть (его
    /// актуализирует TrackContentTitle). Биндинг на строку window.Title здесь
    /// ломает шаблон — у строки нет свойства Title, шапка пустеет всегда.
    /// </summary>
    private static void BindDocumentHeaderToTitle(LayoutDocumentFloatingWindowControl window)
    {
        if (FindDescendant(window, "HeaderContent") is not ContentPresenter header)
            return;

        header.SetBinding(ContentPresenter.ContentProperty,
            new Binding { RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent) });
    }

    /// <summary>
    /// Заголовок окна — заголовок вкладки, видимой в самом окне: активной
    /// (IsActive), если глобально активна вкладка другого окна (например,
    /// главного) — последней активной в этом окне (lastActive), затем
    /// выбранной в панели (IsSelected), затем первой.
    /// </summary>
    private static void UpdateWindowTitle(LayoutFloatingWindowControl window, LayoutContent? lastActive = null)
    {
        var contents = GetLayoutContents(window).ToList();
        var active = contents.FirstOrDefault(c => c.IsActive)
                  ?? (lastActive is not null && contents.Contains(lastActive) ? lastActive : null)
                  ?? contents.FirstOrDefault(c => c.IsSelected)
                  ?? contents.FirstOrDefault();

        window.Title = active?.Title ?? string.Empty;
    }

    /// <summary>
    /// Держит Title окна актуальным: переименование содержимого (вкладки,
    /// адрес страницы), переключение активной/выбранной вкладки, перестройка
    /// layout. Подписка динамическая — вкладка, перетащенная в окно после
    /// открепления, отслеживается наравне с исходными.
    ///
    /// lastActive — последняя активная вкладка этого окна: когда глобальная
    /// активная вкладка уходит в другое окно (главное), IsActive у всех
    /// вкладок этого окна сбрасывается; без lastActive заголовок падал бы на
    /// IsSelected первой панели (не та вкладка). lastActive обновляется при
    /// IsActive=true у вкладки этого окна и при смене LayoutRoot.ActiveContent
    /// на вкладку этого окна; сбрасывается в ResyncSubscriptions, если вкладка
    /// закрыта.
    /// </summary>
    private static void TrackContentTitle(LayoutFloatingWindowControl window)
    {
        LayoutContent? lastActive = null;

        void onContentChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (sender is not LayoutContent content)
                return;

            // Заголовок перечитывается: переименование вкладки, активация
            // (IsActive=true) или выбор (IsSelected=true)
            if (e.PropertyName == nameof(LayoutContent.Title)
                || (e.PropertyName == nameof(LayoutContent.IsActive) && content.IsActive)
                || (e.PropertyName == nameof(LayoutContent.IsSelected) && content.IsSelected))
            {
                if (e.PropertyName == nameof(LayoutContent.IsActive) && content.IsActive)
                    lastActive = content;

                UpdateWindowTitle(window, lastActive);
            }
        }

        var subscribedContents = new HashSet<LayoutContent>();
        var layoutRoot = (window.Model as LayoutFloatingWindow)?.Root as LayoutRoot;

        // Начальный lastActive: активная/выбранная вкладка окна на момент настройки
        // (окно могло быть восстановлено с активной вкладкой). Снимок состава — один,
        // тот же используется в ResyncSubscriptions.
        var initial = GetLayoutContents(window).ToList();
        ResyncSubscriptions(initial);
        lastActive = initial.FirstOrDefault(c => c.IsActive)
                  ?? initial.FirstOrDefault(c => c.IsSelected);

        UpdateWindowTitle(window, lastActive);

        if (layoutRoot is not null)
        {
            layoutRoot.Updated += OnLayoutStructureChanged;
            layoutRoot.PropertyChanged += OnLayoutActiveContentChanged;
        }

        window.Closed += OnFloatingWindowClosed;

        void OnLayoutStructureChanged(object? sender, EventArgs e)
        {
            // Перестройка layout (перенос вкладки, разделение окна на области,
            // докинг): состав подписок и актуальный заголовок — события
            // IsActive/IsSelected=true при drop переноса могут не возникнуть
            // (вкладка активируется уже при старте переноса).
            ResyncSubscriptions();
            UpdateWindowTitle(window, lastActive);
        }

        void OnLayoutActiveContentChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(LayoutRoot.ActiveContent))
                return;

            // Глобальная активная вкладка сменилась (клик по вкладке этого или
            // другого окна, закрытие вкладки): пересинхронизируем подписки;
            // если активная вкладка — в этом окне, запоминаем её как lastActive,
            // иначе оставляем прежнюю (заголовок не «прыгает» на чужую).
            ResyncSubscriptions();

            if (layoutRoot?.ActiveContent is LayoutContent active && subscribedContents.Contains(active))
                lastActive = active;

            UpdateWindowTitle(window, lastActive);
        }

        void ResyncSubscriptions(List<LayoutContent>? snapshot = null)
        {
            var current = snapshot ?? GetLayoutContents(window).ToList();

            foreach (var content in subscribedContents.Where(c => !current.Contains(c)).ToList())
            {
                content.PropertyChanged -= onContentChanged;
                subscribedContents.Remove(content);
            }

            foreach (var content in current)
                if (subscribedContents.Add(content))
                    content.PropertyChanged += onContentChanged;

            if (lastActive is not null && !current.Contains(lastActive))
                lastActive = null;
        }

        void OnFloatingWindowClosed(object? sender, EventArgs e)
        {
            window.Closed -= OnFloatingWindowClosed;

            if (layoutRoot is not null)
            {
                layoutRoot.Updated -= OnLayoutStructureChanged;
                layoutRoot.PropertyChanged -= OnLayoutActiveContentChanged;
            }

            foreach (var content in subscribedContents)
                content.PropertyChanged -= onContentChanged;
        }
    }

    // ------------------------------------------------------------------
    // Максимизация в пределах монитора.
    //
    // WPF максимизирует окно с WindowChrome в прямоугольник «рабочая область
    // монитора + невидимая рамка»: DefWindowProc добавляет к рабочей области
    // толщину рамки со всех сторон, а Window.WmGetMinMaxInfo WPF меняет только
    // ptMin/ptMaxTrackSize — не ptMaxSize/ptMaxPosition. Клиентская область
    // chrome-окна — весь оконный прямоугольник, поэтому контент развёрнутого
    // окна уходит за края монитора (тема VS2013 задаёт GlassFrameThickness="0",
    // окна рисуются без рамки DWM — выступ виден). Хук WM_GETMINMAXINFO ставит
    // максимум окна ровно в рабочую область монитора, на котором окно
    // находится; координаты физические (DPI не важен). Тонкость, ломавшая
    // разворачивание на втором мониторе («окно становится прозрачным и его
    // не видно», одинаково для панели инструментов и окна вкладки):
    // ptMaxPosition — НЕ абсолютные экранные координаты. По документации
    // MINMAXINFO ptMaxSize/ptMaxPosition описывают максимум «на основном
    // мониторе», и window manager переносит точку на монитор максимизации:
    // абсолютные координаты рабочей области удваивали смещение монитора —
    // развёрнутое окно целиком уходило за экран. На основном мониторе
    // (начало 0,0) абсолютные координаты и смещение совпадают, поэтому на
    // первом мониторе разворачивание работало, а на втором ломалось.
    // Правильное значение — смещение рабочей области от начала координат
    // монитора максимизации (rcWork − rcMonitor), см. SetMaximizedBoundsToWorkArea.
    // Хуки HwndSource вызываются в
    // порядке «последний добавленный — первым» (HwndWrapper.AddHook делает
    // Insert(0)), поэтому наш хук выполняется до WindowFilterMessage WPF;
    // WPF затем дописывает только track-размеры и возвращает handled=true —
    // в Windows уходит структура с нашими ptMaxSize/ptMaxPosition.
    // ------------------------------------------------------------------

    private const int WM_GETMINMAXINFO = 0x0024;
    private const uint MONITOR_DEFAULTTONEAREST = 2;

    /// <summary>Подписать окно на перехват максимизации (WM_GETMINMAXINFO).</summary>
    private static void HookMaximizeBounds(LayoutFloatingWindowControl window)
    {
        if (window.IsLoaded)
            AttachMaximizeBoundsHook(window);
        else
            window.SourceInitialized += OnFloatingWindowSourceInitialized;

        window.Closed += OnFloatingWindowClosedForHook;
    }

    private static void OnFloatingWindowSourceInitialized(object? sender, EventArgs e)
    {
        if (sender is not Window window)
            return;

        window.SourceInitialized -= OnFloatingWindowSourceInitialized;
        AttachMaximizeBoundsHook(window);
    }

    private static void AttachMaximizeBoundsHook(Window window)
    {
        if (PresentationSource.FromVisual(window) is HwndSource source && !source.IsDisposed)
            source.AddHook(FilterFloatingWindowMessage);
    }

    private static void OnFloatingWindowClosedForHook(object? sender, EventArgs e)
    {
        if (sender is not Window window)
            return;

        window.Closed -= OnFloatingWindowClosedForHook;
        window.SourceInitialized -= OnFloatingWindowSourceInitialized;

        if (PresentationSource.FromVisual(window) is HwndSource source && !source.IsDisposed)
            source.RemoveHook(FilterFloatingWindowMessage);
    }

    private static IntPtr FilterFloatingWindowMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_GETMINMAXINFO)
            SetMaximizedBoundsToWorkArea(hwnd, lParam);

        return IntPtr.Zero;
    }

    /// <summary>Максимум окна — рабочая область монитора, на котором окно находится.</summary>
    private static void SetMaximizedBoundsToWorkArea(IntPtr hwnd, IntPtr lParam)
    {
        IntPtr monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
        if (monitor == IntPtr.Zero)
            return;

        var monitorInfo = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(monitor, ref monitorInfo))
            return;

        var minMaxInfo = Marshal.PtrToStructure<MINMAXINFO>(lParam);
        // ptMaxPosition — смещение рабочей области от начала координат монитора
        // максимизации (rcWork − rcMonitor), НЕ абсолютные экранные координаты:
        // по документации MINMAXINFO позиция описывается «на основном мониторе»
        // и переносится window manager'ом на монитор максимизации — абсолютные
        // координаты на мониторе с ненулевым началом удваивали смещение и
        // уводили развёрнутое окно целиком за экран. Размер — рабочая область как есть.
        minMaxInfo.ptMaxPosition.X = monitorInfo.rcWork.Left - monitorInfo.rcMonitor.Left;
        minMaxInfo.ptMaxPosition.Y = monitorInfo.rcWork.Top - monitorInfo.rcMonitor.Top;
        minMaxInfo.ptMaxSize.X = monitorInfo.rcWork.Right - monitorInfo.rcWork.Left;
        minMaxInfo.ptMaxSize.Y = monitorInfo.rcWork.Bottom - monitorInfo.rcWork.Top;
        Marshal.StructureToPtr(minMaxInfo, lParam, false);
    }

    private struct POINT
    {
        public int X;
        public int Y;
    }

    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    // Win32-структура читается/записывается через Marshal.PtrToStructure:
    // поля ptReserved/ptMinTrackSize/ptMaxTrackSize кодом не заполняются — CS0649 подавлен
#pragma warning disable CS0649
    private struct MINMAXINFO
    {
        public POINT ptReserved;
        public POINT ptMaxSize;
        public POINT ptMaxPosition;
        public POINT ptMinTrackSize;
        public POINT ptMaxTrackSize;
    }

    #pragma warning restore CS0649

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    /// <summary>
    /// Содержимое floating-окна: RootPanel — панель(и) (ILayoutContainer),
    /// их дети — вкладки (LayoutDocument/LayoutAnchorable).
    /// </summary>
    private static IEnumerable<LayoutContent> GetLayoutContents(LayoutFloatingWindowControl window)
    {
        var rootPanel = window.Model switch
        {
            LayoutDocumentFloatingWindow documentWindow => documentWindow.RootPanel as ILayoutElement,
            LayoutAnchorableFloatingWindow toolWindow => toolWindow.RootPanel as ILayoutElement,
            _ => null
        };

        return EnumerateLayoutContents(rootPanel);
    }

    private static IEnumerable<LayoutContent> EnumerateLayoutContents(ILayoutElement? element)
    {
        if (element is LayoutContent content)
        {
            yield return content;
            yield break;
        }

        if (element is not ILayoutContainer container)
            yield break;

        foreach (var child in container.Children)
            foreach (var inner in EnumerateLayoutContents(child))
                yield return inner;
    }

    /// <summary>
    /// Размер кнопки: локальное значение, если задано; иначе фактический
    /// размер (шаблон мог задать через Style/Setter — Width вернёт NaN);
    /// иначе fallback (9 — как у стандартной иконки темы).
    /// </summary>
    private static double ResolveButtonSize(double local, double actual, double fallback) => !double.IsNaN(local) ? local : actual > 0 ? actual : fallback;

    /// <summary>
    /// Кнопка «Свернуть» в header floating-окна (тема VS2013 не содержит её
    /// в шаблоне): перед PART_PinMaximize добавляется колонка Auto с кнопкой
    /// SystemCommands.MinimizeWindowCommand (CommandBinding на MinimizeWindow
    /// зарегистрирован в LayoutFloatingWindowControl.OnInitialized).
    /// </summary>
    private static void AddMinimizeButton(LayoutFloatingWindowControl window)
    {
        // Кнопка максимизации — точка привязки в шаблоне темы; её родитель — сетка заголовка
        if (FindDescendant(window, "PART_PinMaximize") is not Button maximizeButton || maximizeButton.Parent is not Grid headerGrid)
            return;

        // Кнопка уже вставлена (шаблон не пересоздавался)
        if (headerGrid.Children.OfType<FrameworkElement>().Any(c => c.Name == "PART_PinMinimize"))
            return;

        int column = Grid.GetColumn(maximizeButton);
        headerGrid.ColumnDefinitions.Insert(column, new ColumnDefinition { Width = GridLength.Auto });
        foreach (var child in headerGrid.Children.OfType<FrameworkElement>().ToList())
            if (Grid.GetColumn(child) >= column)
                Grid.SetColumn(child, Grid.GetColumn(child) + 1);

        var maximizeImage = maximizeButton.Content as Path;
        var minimizeButton = new Button
        {
            Name = "PART_PinMinimize",

            Width = ResolveButtonSize(maximizeButton.Width, maximizeButton.ActualWidth, 9),
            Height = ResolveButtonSize(maximizeButton.Height, maximizeButton.ActualHeight, 9),

            Margin = maximizeButton.Margin,
            HorizontalAlignment = maximizeButton.HorizontalAlignment,
            VerticalAlignment = maximizeButton.VerticalAlignment,
            Focusable = false,
            Style = maximizeButton.Style,
            // Microsoft.Windows.Shell — тот же класс, на который AvalonDock
            // зарегистрировал CommandBinding в OnInitialized (не System.Windows.SystemCommands)
            Command = Microsoft.Windows.Shell.SystemCommands.MinimizeWindowCommand,
            CommandParameter = window,
            ToolTip = "Свернуть",
            Content = new Path
            {
                Data = Geometry.Parse("M0,0 H9 V1 H0 Z"),
                Stretch = Stretch.Uniform,
                Width = maximizeImage?.Width ?? 9,
                Height = maximizeImage?.Height ?? 9,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Fill = maximizeImage?.Fill
            }
        };

        WindowChrome.SetIsHitTestVisibleInChrome(minimizeButton, true);
        Grid.SetColumn(minimizeButton, column);
        headerGrid.Children.Add(minimizeButton);
    }

    /// <summary>Рекурсивный поиск элемента шаблона по имени в визуальном дереве.</summary>
    private static FrameworkElement? FindDescendant(DependencyObject root, string name)
    {
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is FrameworkElement element && element.Name == name)
                return element;

            var found = FindDescendant(child, name);
            if (found is not null)
                return found;
        }

        return null;
    }
}
