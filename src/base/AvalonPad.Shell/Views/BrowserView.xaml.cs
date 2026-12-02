using AvalonPad.Shell.Services;
using AvalonPad.Shell.ViewModels;
using System.Windows;
using System.Windows.Controls;

namespace AvalonPad.Shell.Views;

/// <summary>
/// Вид документа-браузера (Shell). Вся механика моста WebView2 ↔ VM — в
/// transient-сервисе <see cref="WebView2Navigator"/>, который контейнер
/// выдаёт вместе с VM (п. 6.8 в docs/architecture.md); code-behind только
/// привязывает мост к своему контролу и запускает инициализацию в Loaded.
/// Предметной логики здесь нет — потому вид и живёт в Shell, а не в
/// приложении; собственный вид браузера приложения (AdamPadBrowserView,
/// п. 6.7) устроен так же и использует тот же мост.
/// </summary>
public partial class BrowserView : UserControl
{
    public BrowserView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        // Мост выдаётся контейнером вместе с VM и связан с ней с рождения;
        // вид находит его у VM, привязывает к своему контролу и запускает
        // инициализацию. false — Runtime недоступен, вкладка остаётся
        // пустой (см. п. 8 «Подводные камни» в docs/architecture.md).
        if (DataContext is BrowserDocumentViewModel vm
            && vm.Navigator is WebView2Navigator navigator)
        {
            navigator.Attach(WebView);
            await navigator.InitializeAsync();
        }
    }
}
