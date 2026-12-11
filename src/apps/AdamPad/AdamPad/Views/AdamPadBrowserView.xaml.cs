using AvalonPad.Shell.Services;
using System.Windows.Controls;

namespace AdamPad.Views;

/// <summary>
/// Вкладка браузера AdamPad: базовый BrowserView Shell со своей панелью
/// навигации в слоте NavigationPanel (docs/architecture.md, п. 6.7). Вид
/// выбирается DataTemplate по типу VM (BrowserViewModel) в App.xaml; VM —
/// наследник базовой, поэтому биндинги совпадают.
///
/// Мост WebView2 ↔ VM общий с Shell: контейнер выдаёт его вместе с VM
/// (transient-сервис <see cref="BrowserNavigator"/>, п. 6.8). Привязку моста
/// к контролу выполняет code-behind базового BrowserView в его Loaded —
/// собственный code-behind AdamPad'у не нужен.
/// </summary>
public partial class AdamPadBrowserView : UserControl
{
    public AdamPadBrowserView()
    {
        InitializeComponent();
    }
}
