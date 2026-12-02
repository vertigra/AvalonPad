using AvalonPad.Shell.ViewModels;
using System.Windows;
using System.Windows.Controls;

namespace AvalonPad.Shell.Views;

/// <summary>
/// Вид документа-браузера (Shell). Вся механика моста WebView2 ↔ VM — в
/// общем адаптере <see cref="WebView2Navigator"/>; code-behind только
/// подставляет VM при смене DataContext и запускает инициализацию в Loaded.
/// Предметной логики здесь нет — потому вид и живёт в Shell, а не в
/// приложении; собственный вид браузера приложения (AdamPadBrowserView,
/// п. 6.7) устроен так же и использует тот же адаптер.
/// </summary>
public partial class BrowserView : UserControl
{
    private readonly WebView2Navigator mNavigator;

    public BrowserView()
    {
        InitializeComponent();

        // Адаптер над своим контролом WebView2 — один на жизнь вида.
        mNavigator = new WebView2Navigator(WebView);

        DataContextChanged += OnDataContextChanged;
        Loaded += OnLoaded;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        // Пересоздание вида AvalonDock: новая VM подставляется адаптеру,
        // и если контрол уже инициализирован — сразу становится её мостом.
        mNavigator.SetViewModel(e.NewValue as BrowserDocumentViewModel);
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        // Инициализация WebView2, подписка на события (однократная) и
        // старт навигации; false — Runtime недоступен, вкладка остаётся
        // пустой (см. п. 8 «Подводные камни» в docs/architecture.md).
        await mNavigator.InitializeAsync();
    }
}
