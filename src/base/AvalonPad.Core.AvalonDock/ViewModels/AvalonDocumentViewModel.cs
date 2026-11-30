using CommunityToolkit.Mvvm.ComponentModel;
using System.ComponentModel;

namespace AvalonPad.Core.AvalonDock.ViewModels;

/// <summary>
/// Базовая виев модель для документов в понимании Avalon Dock
/// </summary>
public partial class AvalonDocumentViewModel : ObservableObject
{
    /// <summary>Идентификатор вкладки (workspace.json, восстановление панелей). Меняется оболочкой.</summary>
    [ObservableProperty]
    [ReadOnly(true)]
    public partial string ContentId { get; set; } = $"doc-{Guid.NewGuid()}";
    private string title = string.Empty;

    private const char modifiedChar = '*';

    /// <summary>
    /// Заголовок вкладки. Показывает «*», если есть несохранённые изменения.
    /// </summary>
    [DisplayName("Заголовок")]
    public string Title
    {
        get  
        {
            //предотвращает задваивание символа *
            if (title.EndsWith(modifiedChar))
                return title;

            return IsModified ? $"{title} {modifiedChar}" : title;
        }
        set
        {
            if (SetProperty(ref title, value))
                OnPropertyChanged(nameof(Title));
        }
    }

    [ObservableProperty]
    public partial string ToolTip { get; set; } = string.Empty;

    /// <summary>Активна ли вкладка. Управляется оболочкой (AvalonDock).</summary>
    [ObservableProperty]
    [ReadOnly(true)]
    public partial bool IsActive { get; set; }

    /// <summary>
    /// При изменении IsModified = true в Title добавиться *
    /// </summary>
    /// <summary>Есть несохранённые изменения (признак в заголовке вкладки).</summary>
    [ObservableProperty]
    [ReadOnly(true)]
    [NotifyPropertyChangedFor(nameof(Title))]
    public partial bool IsModified { get; set; }

    /// <summary>
    /// Сохранить документ. Возвращает false при отмене.
    /// </summary>
    public virtual bool SaveToFile() => false;

    /// <summary>
    /// Подтвердить закрытие. Возвращает false, чтобы отменить.
    /// </summary>
    public virtual bool ConfirmClose() => true;
}
