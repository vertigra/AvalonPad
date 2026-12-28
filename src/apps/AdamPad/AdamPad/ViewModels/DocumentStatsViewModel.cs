using AvalonPad.Core.AvalonDock.Services;
using AvalonPad.Core.AvalonDock.ViewModels;
using AvalonPad.Shell.ViewModels;
using CommunityToolkit.Mvvm.ComponentModel;
using System;
using System.ComponentModel;
using System.Linq;

namespace AdamPad.ViewModels;

/// <summary>
/// Содержимое слота <see cref="BasePropertiesToolboxViewModel.ExtensionContent"/>:
/// сводка активного текстового документа (символы/слова/строки). Демонстрация
/// «дополнения» разметки базовой панели: Shell отводит место (ContentPresenter
/// в PropertiesToolView), разметку блока даёт DataTemplate приложения по типу
/// этой VM — базовый вид при этом не наследуется и не дублируется.
///
/// Живёт синглтоном рядом с панелью: сам следит за ActiveDocument через
/// IDockWindowService и за PropertyChanged активного документа, поэтому
/// панель не обязана его пересоздавать или оповещать.
/// </summary>
public sealed partial class DocumentStatsViewModel : ObservableObject
{
    private readonly IDockWindowService mDockWindowService;
    private AvalonDocumentViewModel? mTrackedDocument;

    public DocumentStatsViewModel(IDockWindowService dockWindowService)
    {
        mDockWindowService = dockWindowService;
        mDockWindowService.PropertyChanged += OnDockPropertyChanged;

        Track(dockWindowService.ActiveDocument);
    }

    /// <summary>
    /// Есть ли активный редактируемый документ (иначе футер скрыт).
    /// </summary>
    [ObservableProperty]
    public partial bool HasEditor { get; private set; }

    /// <summary>
    /// Символов в тексте активного редактора.
    /// </summary>
    [ObservableProperty]
    public partial string Symbols { get; private set; } = "0";

    /// <summary>
    /// Слов в тексте активного редактора.
    /// </summary>
    [ObservableProperty]
    public partial string Words { get; private set; } = "0";

    /// <summary>
    /// Строк в тексте активного редактора.
    /// </summary>
    [ObservableProperty]
    public partial string Lines { get; private set; } = "0";

    private void OnDockPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IDockWindowService.ActiveDocument))
            Track(mDockWindowService.ActiveDocument);
    }

    private void Track(AvalonDocumentViewModel? document)
    {
        if (ReferenceEquals(mTrackedDocument, document))
            return;

        if (mTrackedDocument is not null)
            mTrackedDocument.PropertyChanged -= OnDocumentPropertyChanged;

        mTrackedDocument = document;

        if (mTrackedDocument is not null)
            mTrackedDocument.PropertyChanged += OnDocumentPropertyChanged;

        Refresh();
    }

    private void OnDocumentPropertyChanged(object? sender, PropertyChangedEventArgs e) => Refresh();

    private void Refresh()
    {
        if (mTrackedDocument is not EditorTabViewModel editor)
        {
            HasEditor = false;
            return;
        }

        HasEditor = true;
        Symbols = editor.Content.Length.ToString("N0");
        Words = CountWords(editor.Content).ToString("N0");
        Lines = CountLines(editor.Content).ToString("N0");
    }

    /// <summary>Слова — непустые сегменты, разделённые пробельными символами.</summary>
    private static int CountWords(string text) => string.IsNullOrWhiteSpace(text) ? 0 : text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;

    /// <summary>Строки по переносам; пустой текст — 0 строк.</summary>
    private static int CountLines(string text)
    {
        if (string.IsNullOrEmpty(text))
            return 0;

        // Каждому \n соответствует новая строка (\r\n считается один раз)
        return text.Count(c => c == '\n') + 1;
    }
}
