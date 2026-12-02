using AvalonPad.Core.AvalonDock.Services;
using AvalonPad.Core.AvalonDock.ViewModels;
using AvalonPad.Shell.ViewModels;

namespace AdamPad.ViewModels;

/// <summary>
/// Панель «Свойства» AdamPad — наследник базовой панели Shell
/// (<see cref="PropertiesToolboxViewModel"/>). Строки отражения строит база
/// (BuildPropertyRows); наследник добавляет вычисляемую строку «Приложение»
/// (пример точки расширения — конструктор PropertyItemViewModel от делегата)
/// и подставляет в слот
/// <see cref="PropertiesToolboxViewModel.ExtensionContent"/> сводку активного
/// документа (<see cref="DocumentStatsViewModel"/>) — приложение «дополняет»
/// разметку панели, не наследуя сам вид.
///
/// Вид — собственный UserControl приложения AdamPadPropertiesToolView:
/// DataTemplate по типу наследника в App.xaml указывает на него (полное
/// переопределение разметки, см. docs/architecture.md, п. 6.6); вернуть
/// базовую разметку — заменить вид в шаблоне на PropertiesToolView Shell.
/// ContentId наследуется от базы, поэтому сохранённые layout/workspace
/// пользователей продолжают подхватывать панель без изменений.
/// </summary>
public sealed class AdamPadPropertiesToolboxViewModel : PropertiesToolboxViewModel
{
    public AdamPadPropertiesToolboxViewModel(IDockWindowService dockWindowService, DocumentStatsViewModel documentStats)
        : base(dockWindowService)
    {
        // Слот дополнения разметки: и базовый вид Shell, и собственный вид
        // приложения показывают этот блок под таблицей свойств; пустой слот
        // не занимает места. DocumentStatsViewModel сам следит за активным
        // документом, панель его не оповещает
        ExtensionContent = documentStats;
    }

    /// <summary>
    /// Строки AdamPad добавляются ПОСЛЕ строк отражения базы — базовые
    /// свойства документа остаются наверху панели, предметные строки ниже.
    /// Обновление живое: панель перечитывает значения при каждом
    /// PropertyChanged активного документа. Статистика документа
    /// (символы/слова/строки) переехала из строк таблицы в футер — слот
    /// ExtensionContent (<see cref="DocumentStatsViewModel"/>).
    /// </summary>
    protected override void BuildPropertyRows(AvalonDocumentViewModel document)
    {
        base.BuildPropertyRows(document);

        // Константа приложения — одна и та же для любого активного документа.
        // Пример вычисляемой строки PropertyItemViewModel(имя, делегат, тип):
        // у документа такого свойства нет, а логика принадлежит приложению
        Properties.Add(new PropertyItemViewModel("Приложение", () => "AdamPad", "string"));

        // Другим типам документов свои строки добавляет такой же if —
        // механизм один для всех типов (см. docs/architecture.md, п. 6.4)
    }
}
