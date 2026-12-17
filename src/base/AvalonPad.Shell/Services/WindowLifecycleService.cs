using AvalonDock;
using AvalonDock.Controls;
using AvalonDock.Layout;
using AvalonPad.Core.AvalonDock.Services;
using Microsoft.Windows.Shell;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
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
/// и регистрирует DockingManager в IDockingManagerProvider.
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
/// </summary>
public interface IWindowLifecycleService
{
    /// <summary>Подписать окно на события жизненного цикла.</summary>
    void Attach(Window window, DockingManager dockManager);
}

public sealed class WindowLifecycleService : IWindowLifecycleService
{
    private readonly IDockingManagerProvider mDockingManagerProvider;

    /// <summary>
    /// Признак «настроено» — защита от повторной настройки одного окна:
    /// конфигурация вызывается и из события создания, и из прохода после LayoutChanged.
    /// </summary>
    private static readonly DependencyProperty IsConfiguredProperty =
        DependencyProperty.RegisterAttached("IsConfigured", typeof(bool), typeof(WindowLifecycleService),
            new PropertyMetadata(false));

    public WindowLifecycleService(IDockingManagerProvider managerProvider)
    {
        mDockingManagerProvider = managerProvider;
    }

    public void Attach(Window window, DockingManager dockManager)
    {
        window.Loaded += OnLoaded;
        window.Closed += OnClosed;

        // Откреплённые окна — настройка как полноценных окон Windows (оба пути
        // создания, см. комментарий интерфейса)
        dockManager.LayoutFloatingWindowControlCreated += OnFloatingWindowControlCreated;
        dockManager.LayoutChanged += OnLayoutChanged;

        // --- Локальные обработчики — захватывают window и dockManager из замыкания ---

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
            dockManager.LayoutFloatingWindowControlCreated -= OnFloatingWindowControlCreated;
            dockManager.LayoutChanged -= OnLayoutChanged;

            if (window.DataContext is IWindowLifecycleAware aware)
                aware.OnWindowClosed(window);

            // Чистим ссылку, чтобы не держать DockingManager в памяти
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
        if (Application.Current is null)
            return;

        Application.Current.Dispatcher.BeginInvoke(new Action(() =>
        {
            if (Application.Current is null)
                return;

            foreach (Window window in Application.Current.Windows)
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
    /// - Title = заголовок активного содержимого: Window.Title AvalonDock не задаёт —
    ///   в панели задач кнопка была без подписи; подписка на PropertyChanged
    ///   содержимого держит заголовок актуальным (переименование вкладки,
    ///   адрес страницы), отписка — в Closed окна;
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

        UpdateWindowTitle(window);
        TrackContentTitle(window);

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

    /// <summary>Заголовок окна — заголовок активного содержимого (вкладки).</summary>
    private static void UpdateWindowTitle(LayoutFloatingWindowControl window)
    {
        var contents = GetLayoutContents(window).ToList();
        var active = contents.FirstOrDefault(c => c.IsActive) ?? contents.FirstOrDefault();
        window.Title = active?.Title ?? string.Empty;
    }

    /// <summary>Держит Title окна актуальным при переименовании содержимого.</summary>
    private static void TrackContentTitle(LayoutFloatingWindowControl window)
    {
        PropertyChangedEventHandler onTitleChanged = (_, e) =>
        {
            if (e.PropertyName == nameof(LayoutContent.Title))
                UpdateWindowTitle(window);
        };

        var contents = GetLayoutContents(window).ToList();
        foreach (var content in contents)
            content.PropertyChanged += onTitleChanged;

        window.Closed += (_, _) =>
        {
            foreach (var content in contents)
                content.PropertyChanged -= onTitleChanged;
        };
    }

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
    /// Кнопка «Свернуть» в header floating-окна (тема VS2013 не содержит её
    /// в шаблоне): перед PART_PinMaximize добавляется колонка Auto с кнопкой
    /// SystemCommands.MinimizeWindowCommand (CommandBinding на MinimizeWindow
    /// зарегистрирован в LayoutFloatingWindowControl.OnInitialized).
    /// </summary>
    private static void AddMinimizeButton(LayoutFloatingWindowControl window)
    {
        // Кнопка максимизации — точка привязки в шаблоне темы; её родитель — сетка заголовка
        if (FindDescendant(window, "PART_PinMaximize") is not Button maximizeButton
            || maximizeButton.Parent is not Grid headerGrid)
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
            Width = maximizeButton.Width,
            Height = maximizeButton.Height,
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
