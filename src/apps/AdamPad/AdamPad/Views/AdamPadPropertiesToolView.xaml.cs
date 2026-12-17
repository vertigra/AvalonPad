using System.Windows.Controls;

namespace AdamPad.Views;

/// <summary>
/// Собственная разметка панели «Свойства» AdamPad — полное переопределение
/// базовой PropertiesToolView (docs/architecture.md, п. 6.6). Вид выбирается
/// DataTemplate по типу VM в App.xaml; VM — та же базовая, поэтому биндинги
/// (Properties, SelectedObjectName, HasDocument, ExtensionContent) совпадают.
/// Наследовать сам UserControl Shell через x:Class не нужно: Content базовой
/// разметки при этом всё равно заменяется целиком — DataTemplate проще и
/// делает то же самое одной строкой.
/// </summary>
public partial class AdamPadPropertiesToolView : UserControl
{
    public AdamPadPropertiesToolView() => InitializeComponent();
}
