using AvalonPad.Core.AvalonDock.Services;
using AvalonPad.Core.AvalonDock.ViewModels;
using AvalonPad.Shell.ViewModels;
using System;
using System.Linq;

namespace AdamPad.ViewModels;

/// <summary>
/// Панель «Свойства» AdamPad — наследник базовой панели Shell
/// (<see cref="PropertiesToolboxViewModel"/>). База строит строки отражением
/// по публичным свойствам активного документа (и это работает для всех типов
/// документов: редактор, браузер, настройки); наследник добавляет поверх них
/// свои, предметные строки AdamPad — константу приложения и вычисляемые
/// счётчики активного текстового документа, которых у документа как свойств
/// нет (считать их в EditorTabViewModel — лишнее состояние, место им именно
/// в панели приложения).
///
/// Вид общий — PropertiesToolView Shell: DataTemplate по типу наследника в
/// App.xaml указывает на тот же вид, что и базовая панель. ContentId
/// наследуется от базы, поэтому сохранённые layout/workspace пользователей
/// продолжают подхватывать панель без изменений.
/// </summary>
public sealed class AdamPadPropertiesToolboxViewModel : PropertiesToolboxViewModel
{
    public AdamPadPropertiesToolboxViewModel(IDockWindowService dockWindowService)
        : base(dockWindowService)
    {
    }

    /// <summary>
    /// Строки AdamPad добавляются ПОСЛЕ строк отражения базы — базовые
    /// свойства документа остаются наверху панели, предметные строки ниже.
    /// Обновление живое: панель перечитывает значения при каждом
    /// PropertyChanged активного документа, поэтому счётчики следят за
    /// правкой текста и переключением вкладок.
    /// </summary>
    protected override void BuildPropertyRows(AvalonDocumentViewModel document)
    {
        base.BuildPropertyRows(document);

        // Константа приложения — одна и та же для любого активного документа
        Properties.Add(new PropertyItemViewModel("Приложение", () => "AdamPad", "string"));

        // Вычисляемые свойства текстового документа — пример предметной
        // строки, которой в базовой панели не могло быть: у документа таких
        // свойств нет, а логика принадлежит приложению, а не Shell
        if (document is EditorTabViewModel editor)
        {
            Properties.Add(new PropertyItemViewModel(
                "Символов", () => editor.Content.Length.ToString("N0"), "int"));
            Properties.Add(new PropertyItemViewModel(
                "Слов", () => CountWords(editor.Content).ToString("N0"), "int"));
            Properties.Add(new PropertyItemViewModel(
                "Строк", () => CountLines(editor.Content).ToString("N0"), "int"));
        }

        // Другим типам документов свои строки добавляет такой же if —
        // механизм один для всех типов (см. docs/architecture.md, п. 6.4)
    }

    /// <summary>Слова — непустые сегменты, разделённые пробельными символами.</summary>
    private static int CountWords(string text) => string.IsNullOrWhiteSpace(text)
        ? 0
        : text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;

    /// <summary>Строки по переносам; пустой текст — 0 строк.</summary>
    private static int CountLines(string text)
    {
        if (string.IsNullOrEmpty(text))
            return 0;

        // Каждому \n соответствует новая строка (\r\n считается один раз)
        return text.Count(c => c == '\n') + 1;
    }
}
