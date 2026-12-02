using AvalonPad.Shell.ViewModels;
using AvalonPad.Shell.Views;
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
/// Мост WebView2 ↔ VM не копируется из Shell: код-бихайнд создаёт общий
/// адаптер <see cref="WebView2Navigator"/> над своим контролом WebView2 —
/// тот же класс, что использует базовый BrowserView.
/// </summary>
public partial class AdamPadBrowserView : UserControl
{
    private readonly WebView2Navigator mNavigator;

    public AdamPadBrowserView()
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
