using CommunityToolkit.Mvvm.ComponentModel;
using System.Collections.ObjectModel;
using System.Windows.Input;

namespace AvalonPad.Shell.ViewModels;

/// <summary>
/// Элемент меню для привязки (Shell). Header == null — разделитель.
/// Дети — вложенные пункты; CommandParameter — параметр команды
/// (например, имя темы для SetThemeCommand).
/// IsChecked — отметка галочкой (подменю «Темы»); обновляется владельцем меню.
/// </summary>
public sealed partial class MenuItemViewModel : ObservableObject
{
    public static MenuItemViewModel Separator() => new();
    private MenuItemViewModel()
    {
        Children = [];
    }

    public MenuItemViewModel(string header, ICommand? command, string? inputGesture = null, object? commandParameter = null) : this()
    {
        Header = header;
        Command = command;
        InputGesture = inputGesture;
        CommandParameter = commandParameter;
    }

    public string? Header { get; }
    public ICommand? Command { get; }
    public string? InputGesture { get; }
    public object? CommandParameter { get; }
    public bool IsSeparator => Header is null;
    public ObservableCollection<MenuItemViewModel> Children { get; }

    /// <summary>
    /// Отметка галочкой (MenuItem.IsChecked). Меняет владелец пункта.
    /// </summary>
    [ObservableProperty]
    public partial bool IsChecked { get; set; }
}
