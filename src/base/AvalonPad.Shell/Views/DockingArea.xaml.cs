using AvalonDock;
using System.Windows.Controls;

namespace AvalonPad.Shell.Views;

/// <summary>
/// Докинг-область оболочки: DockingManager, стартовая структура layout,
/// тема и StyleSelector. Окно приложения вставляет её одной строкой —
/// &lt;shellviews:DockingArea /&gt; — и строит вокруг неё собственное меню.
/// WindowManager-привязки (Documents/Anchorables) идут к DataContext окна,
/// т.е. к MainViewModel наследника MainViewModelBase.
/// </summary>
public partial class DockingArea : UserControl
{
    public DockingArea()
    {
        InitializeComponent();
    }

    /// <summary>
    /// DockingManager области. Окно приложения передаёт его в
    /// IWindowLifecycleService.Attach(window, manager) в своём конструкторе.
    /// </summary>
    public DockingManager Manager => dockManager;
}
