using AvalonDock;
using AvalonPad.Core.AvalonDock.Services;
using System.Windows;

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

        //return;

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
            if (window.DataContext is IWindowLifecycleAware aware)
                aware.OnWindowClosed(window);

            // Чистим ссылку, чтобы не держать DockingManager в памяти
            mDockingManagerProvider.Manager = null;
        }
    }
}
