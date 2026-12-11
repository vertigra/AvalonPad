using AvalonPad.Shell.Services;
using AvalonPad.Shell.ViewModels;
using System.Windows;
using System.Windows.Controls;

namespace AvalonPad.Shell.Views;

public partial class BrowserView : UserControl
{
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

    public static readonly DependencyProperty IsNavigationPanelVisibleProperty =
    DependencyProperty.Register(
        nameof(IsNavigationPanelVisible),
        typeof(bool),
        typeof(BrowserView),
        new FrameworkPropertyMetadata(
            true,
            FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
            OnIsNavigationPanelVisibleChanged));

    public bool IsNavigationPanelVisible
    {
        get => (bool)GetValue(IsNavigationPanelVisibleProperty);
        set => SetValue(IsNavigationPanelVisibleProperty, value);
    }

    private static void OnIsNavigationPanelVisibleChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is BrowserView view && e.NewValue is bool isVisible)
        {
            view.NavPresenter.Visibility = isVisible ? Visibility.Visible : Visibility.Collapsed;
            view.InvalidateMeasure();
        }
    }



    public BrowserView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is BaseBrowserViewModel vm && vm.Navigator is BrowserNavigator navigator)
        {
            navigator.Attach(WebView);
            await navigator.InitializeAsync();
        }
    }
}
