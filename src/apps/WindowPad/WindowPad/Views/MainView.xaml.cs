using AvalonPad.Shell.Services;
using System.Windows;
using WindowPad.ViewModels;

namespace WindowPad.Views;

/// <summary>
/// Главное окно WindowPad. Code-behind минимален: DataContext из DI
/// и подключение сервиса жизненного цикла с DockingManager'ом
/// докинг-области (Shell). Вся логика — в WindowPad.ViewModels.MainViewModel.
/// </summary>
public partial class MainView : Window
{
    public MainView(MainViewModel viewModel, IWindowLifecycleService lifecycle)
    {
        DataContext = viewModel;

        InitializeComponent();

        lifecycle.Attach(this, DockArea.Manager);
    }
}
