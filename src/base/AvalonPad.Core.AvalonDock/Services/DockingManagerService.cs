using AvalonDock.Core;

namespace AvalonPad.Core.AvalonDock.Services;

/// <summary>
/// Holder для DockingManager. Главное окно приложения устанавливает ссылку
/// при загрузке (через IWindowLifecycleService), IDockEventBinder — подписывается на изменения.
/// </summary>
public interface IDockingManagerService
{
    IDockingManager? Manager { get; set; }
    event EventHandler? ManagerChanged;
}

public sealed class DockingManagerService : IDockingManagerService
{
    // volatile: Manager читается из подписчиков ManagerChanged (DockEventBinder),
    // потенциально — не из UI-потока (тесты, фоновый резолв). Сеттер — UI-поток
    // (WindowLifecycleService.OnLoaded/OnClosed), но видимость записи для чтения
    // из другого потока обеспечена.
    private volatile IDockingManager? mDockingManager;

    public IDockingManager? Manager
    {
        get => mDockingManager;
        set
        {
            if (ReferenceEquals(mDockingManager, value))
                return;

            mDockingManager = value;

            ManagerChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public event EventHandler? ManagerChanged;
}
