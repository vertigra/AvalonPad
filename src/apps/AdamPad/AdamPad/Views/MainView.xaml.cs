using AdamPad.ViewModels;
using AvalonPad.Shell.Services;
using System.Windows;

namespace AdamPad.Views;

/// <summary>
/// Главное окно AdamPad. Code-behind минимален: DataContext из DI
/// и подключение сервиса жизненного цикла с DockingManager'ом
/// докинг-области (Shell). Вся логика — в AdamPad.ViewModels.MainViewModel.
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
