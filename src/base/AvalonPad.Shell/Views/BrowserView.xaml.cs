using AvalonPad.Shell.Services;
using AvalonPad.Shell.ViewModels;
using System.Windows;
using System.Windows.Controls;

namespace AvalonPad.Shell.Views;

/// <summary>
/// Вид базового документа-браузера (Shell). Предметной логики здесь нет.
/// Панель навигации — слот: приложение может подставить свою разметку через
/// свойство <see cref="NavigationPanel"/> (см. AdamPadBrowserView, п. 6.7);
/// при пустом слоте видна стандартная панель — статический элемент дерева
/// вида, триггер управляет только её Visibility (без x:Shared и подмены
/// контента — см. docs/avalonpad-navigation-panel.md). Видимость слота
/// целиком управляется VM вкладки — BaseBrowserViewModel.IsNavigationPanelVisible.
///
/// Мост WebView2 ↔ VM — transient-сервис <see cref="AvalonPad.Shell.Services.BrowserNavigatorService"/>
/// (п. 6.8 в docs/architecture.md): контейнер выдаёт его вместе с VM,
/// code-behind только привязывает мост к контролу и запускает инициализацию
/// в Loaded. false от InitializeAsync — Runtime недоступен, вкладка остаётся
/// пустой (см. п. 8 «Подводные камни» в docs/architecture.md).
/// </summary>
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

    public BrowserView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        // async void: исключение здесь не поймает ничто выше — приложение
        // падает. Сбой инициализации (Attach/InitializeAsync, Runtime,
        // общая среда WebView2) не должен ронять окно: локальный барьер,
        // вкладка остаётся пустой (см. п. 2.1 code-review.md — глобальная
        // обработка исключений делается отдельным пунктом).
        try
        {
            if (DataContext is BaseBrowserViewModel vm && vm.Navigator is BrowserNavigatorService navigator)
            {
                navigator.Attach(WebView);
                await navigator.InitializeAsync();
            }
        }
        catch (Exception)
        {
            // Вкладка остаётся пустой; детали — в логах моста (BrowserNavigator).
        }
    }
}
