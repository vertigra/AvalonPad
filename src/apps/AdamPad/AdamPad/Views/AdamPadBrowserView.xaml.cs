using AvalonPad.Shell.Services;
using AvalonPad.Shell.ViewModels;
using System.Windows;
using System.Windows.Controls;

namespace AdamPad.Views;

/// <summary>
/// Собственная разметка вкладки браузера AdamPad — полное переопределение
/// базового BrowserView (docs/architecture.md, п. 6.7). Вид выбирается
/// DataTemplate по типу VM (AdamPadBrowserDocumentViewModel) в App.xaml;
/// VM — наследник базовой, поэтому биндинги совпадают. Наследовать сам
/// UserControl Shell через x:Class не нужно: Content базовой разметки при
/// этом всё равно заменяется целиком — DataTemplate проще и делает то же
/// самое одной строкой (см. п. 6.6 про панель «Свойства»). 
///
/// Мост WebView2 ↔ VM не копируется из Shell: контейнер выдаёт его вместе
/// с VM (transient-сервис <see cref="WebView2Navigator"/>, п. 6.8) — тот же
/// класс, что использует базовый BrowserView; code-behind привязывает мост
/// к своему контролу.
/// </summary>
public partial class AdamPadBrowserView : UserControl
{
    public AdamPadBrowserView()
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
