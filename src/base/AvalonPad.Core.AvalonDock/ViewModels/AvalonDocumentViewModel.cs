using CommunityToolkit.Mvvm.ComponentModel;
using System.ComponentModel;

namespace AvalonPad.Core.AvalonDock.ViewModels;

/// <summary>
/// Базовая виев модель для документов в понимании Avalon Dock
/// Док по атрибутам avalonpad-property-attributes.md
/// Для изменения атрибутов следует переопределить поле в наследнике
/// </summary>
public partial class AvalonDocumentViewModel : ObservableObject
{
    private string mTitle = string.Empty;
    private const char cModifiedChar = '*';


    /// <summary>
    /// Идентификатор вкладки (workspace.json, восстановление панелей). Меняется оболочкой.
    /// </summary>
    [ObservableProperty]
    [Browsable(false)]
    public virtual partial string ContentId { get; set; } = $"doc-{Guid.NewGuid()}";

    /// <summary>
    /// Заголовок вкладки. Показывает «*», если есть несохранённые изменения.
    /// </summary>
    [DisplayName("Заголовок")]
    [Browsable(false)]
    [ReadOnly(true)]
    public virtual string Title
    {
        get  
        {
            //предотвращает задваивание символа *
            if (mTitle.EndsWith(cModifiedChar))
                return mTitle;

            return IsModified ? $"{mTitle} {cModifiedChar}" : mTitle;
        }
        set
        {
            if (SetProperty(ref mTitle, value))
                OnPropertyChanged(nameof(Title));
        }
    }

    [ObservableProperty]
    [ReadOnly(true)]
    [Browsable(false)]
    public virtual partial string ToolTip { get; set; } = string.Empty;

    /// <summary>
    /// Активна ли вкладка. Управляется оболочкой (AvalonDock).
    /// </summary>
    [ObservableProperty]
    [Browsable(false)]
    public virtual partial bool IsActive { get; set; }

    /// <summary>
    /// При изменении IsModified = true в Title добавиться *
    /// Есть несохранённые изменения (признак в заголовке вкладки).
    /// </summary>
    [ObservableProperty]
    [Browsable(false)]
    [NotifyPropertyChangedFor(nameof(Title))]
    public virtual partial bool IsModified { get; set; }

    /// <summary>
    /// Сохранить документ. Возвращает false при отмене.
    /// </summary>
    public virtual bool SaveToFile() => false;

    /// <summary>
    /// Подтвердить закрытие. Возвращает false, чтобы отменить.
    /// </summary>
    public virtual bool ConfirmClose() => true;
}
