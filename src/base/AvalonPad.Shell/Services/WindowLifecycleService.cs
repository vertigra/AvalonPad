using AvalonDock;
using AvalonDock.Controls;
using AvalonPad.Core.AvalonDock.Services;
using System.Windows;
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
/// Здесь же — показ откреплённых (floating) окон в панели задач Windows:
/// AvalonDock v5 при создании floating-окна жёстко задаёт ShowInTaskbar=false
/// (DockingManager.CreateViewForModel и StartDraggingFloatingWindowFor*),
/// окно живёт поверх главного, и откреплённую вкладку/панель без кнопки
/// в taskbar легко потерять. Покрываются оба пути создания окна:
/// перетаскивание — событие LayoutFloatingWindowControlCreated (окно приходит
/// до Show()); восстановление сохранённого layout — LayoutChanged с
/// контрольным проходом по окнам приложения (этот путь событие не поднимает).
/// Отдельные окна панелей («Вид → Окно», DetachAnchorableToWindow) показывают
/// кнопку в taskbar сами — они не трогаются.
/// </summary>
public interface IWindowLifecycleService
{
    /// <summary>Подписать окно на события жизненного цикла.</summary>
    void Attach(Window window, DockingManager dockManager);
}

public sealed class WindowLifecycleService : IWindowLifecycleService
{
    private readonly IDockingManagerProvider mDockingManagerProvider;

    public WindowLifecycleService(IDockingManagerProvider managerProvider)
    {
        mDockingManagerProvider = managerProvider;
    }

    public void Attach(Window window, DockingManager dockManager)
    {
        window.Loaded += OnLoaded;
        window.Closed += OnClosed;

        // Откреплённые окна — кнопка в панели задач (оба пути создания, см.
        // комментарий интерфейса)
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
    /// показано — достаточно включить кнопку в панели задач.
    /// </summary>
    private void OnFloatingWindowControlCreated(object? sender, LayoutFloatingWindowControlCreatedEventArgs e)
        => e.LayoutFloatingWindowControl.ShowInTaskbar = true;

    /// <summary>
    /// Загрузка/замена layout: floating-окна из сохранённого layout создаются
    /// в DockingManager.CreateViewForModel без события
    /// LayoutFloatingWindowControlCreated и с ShowInTaskbar=false. Контрольный
    /// проход по окнам приложения: ApplicationIdle срабатывает позже
    /// отложенных Show() AvalonDock (DispatcherPriority.Send), поэтому все
    /// восстановленные окна к этому моменту уже в Application.Current.Windows.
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
                    floating.ShowInTaskbar = true;
        }), DispatcherPriority.ApplicationIdle);
    }
}
