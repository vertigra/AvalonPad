using AvalonPad.Core.AvalonDock.Model;
using AvalonPad.Core.AvalonDock.Services;
using AvalonPad.Core.AvalonDock.ViewModels;
using AvalonPad.Core.Services;
using AvalonPad.Core.Services.AvalonDock;
using AvalonPad.Shell.Messages;
using AvalonPad.Shell.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;

namespace AvalonPad.Shell.ViewModels;

/// <summary>
/// База главной ViewModel приложения: докинг, темы, стандартные команды оболочки,
/// коллекции меню. У каждого приложения — свой наследник (MainViewModel в WinExe):
/// он задаёт AppTitle, регистрирует свои панели (RegisterTools) и наполняет меню
/// своими пунктами в переопределениях Append* (см. BuildAppMenuItems).
///
/// Наследование — и есть контракт «Shell ↔ приложение»: Shell не знает типы
/// приложений в компиляции, приложение знает Shell и использует всё готовое.
/// </summary>
public abstract partial class BaseMainViewModel : ObservableObject, IWindowLifecycleAware
{
    #region Services

    private readonly IToolboxService mToolboxService;
    private readonly IThemeService mThemeService;
    private readonly IDockWindowService mDockWindowService;
    private readonly IPersistenceService mPersistenceService;
    private readonly ILogService<BaseMainViewModel> mLogService;
    private readonly IMessenger mMessenger;

    #endregion

    protected BaseMainViewModel(
        IToolboxService toolboxService,
        IThemeService themeService,
        IDockWindowService dockWindowService,
        IPersistenceService persistenceService,
        ILogService<BaseMainViewModel> logService,
        IMessenger messenger)
    {
        mToolboxService = toolboxService;
        mThemeService = themeService;
        mDockWindowService = dockWindowService;
        mPersistenceService = persistenceService;
        mLogService = logService;
        mMessenger = messenger;

        mLogService.LogInformation("Приложение запущено.");

        // Подписки
        mDockWindowService.PropertyChanged += OnDocumentPropertyChanged;
        mThemeService.PropertyChanged += ThemePropertyChanged;

        BuildAppMenuItems();
    }

    /// <summary>
    /// Собрать меню приложения. Вызывается из конструктора базы, поэтому
    /// переопределения Append* исполняются ещё до тела конструктора наследника:
    /// им доступны коллекции меню и команды [RelayCommand] (ленивые
    /// свойства-геттеры), но не поля, назначаемые в конструкторе наследника.
    /// </summary>
    protected virtual void BuildAppMenuItems()
    {
        AppendStandardFileItems(FileMenuItems);
        AppendStandardThemesItems(ThemesMenuItems);
        AppendStandardToolsItems(ToolsMenuItems);
        AppendStandardHelpItems(HelpMenuItems);
    }

    #region Меню приложения

    /// <summary>
    /// Пункты меню «Файл»: приложение добавляет свои, затем вызывает AppendStandardFileItems.
    /// </summary>
    public ObservableCollection<MenuItemViewModel> FileMenuItems { get; } = [];

    /// <summary>
    /// Пункты меню «Панели инструментов» — приложение наполняет сам.
    /// </summary>
    public ObservableCollection<MenuItemViewModel> ToolsMenuItems { get; } = [];

    /// <summary>
    /// Пункты подменю «Темы» — собраны в конструкторе базы, владеет Shell.
    /// </summary>
    public ObservableCollection<MenuItemViewModel> ThemesMenuItems { get; } = [];

    /// <summary>
    /// Пункты подменю «Справка».
    /// </summary>
    public ObservableCollection<MenuItemViewModel> HelpMenuItems { get; } = [];

    /// <summary>
    /// Добавить в «Файл» стандартные пункты Shell: Сохранить, Закрыть документ,
    /// разделитель, Выход. Вызывать после добавления собственных пунктов приложения.
    /// </summary>
    protected virtual void AppendStandardFileItems(ObservableCollection<MenuItemViewModel> fileMenuItems)
    {
        fileMenuItems.Add(new MenuItemViewModel("Сохранить", SaveFileCommand, "Ctrl+S"));
        fileMenuItems.Add(new MenuItemViewModel("Закрыть документ", CloseDocumentCommand, "Ctrl+W"));
        fileMenuItems.Add(MenuItemViewModel.Separator());
        fileMenuItems.Add(new MenuItemViewModel("Выход", ExitCommand));
    }

    /// <summary>
    /// Подменю «Темы» — стандартное для всех приложений, строится здесь.
    /// Галочка обновляется в ThemePropertyChanged при смене темы.
    /// </summary>
    protected virtual void AppendStandardThemesItems(ObservableCollection<MenuItemViewModel> themeMenuItems)
    {
        foreach (ThemeInfo theme in mThemeService.AvailableThemes)
        {
            themeMenuItems.Add(new MenuItemViewModel(theme.DisplayName, SetThemeCommand, commandParameter: theme.Name)
            {
                IsChecked = string.Equals(theme.Name, mThemeService.CurrentTheme?.Name, StringComparison.OrdinalIgnoreCase)
            });
        }
    }

    /// <summary>
    /// Пункты меню «Панели инструментов». Приложение наполняет само. Пустой по умолчанию.
    /// </summary>
    protected virtual void AppendStandardToolsItems(ObservableCollection<MenuItemViewModel> toolsMenuItems)
    {
    }

    /// <summary>
    /// Пункты подменю «Справка». Приложение наполняет само. Пустой по умолчанию.
    /// </summary>
    protected virtual void AppendStandardHelpItems(ObservableCollection<MenuItemViewModel> helpMenuItems)
    {
    }

    #endregion

    // --- Что обязан определить приложение ---

    /// <summary>
    /// Заголовок главного окна (окно биндится на {Binding AppTitle}).
    /// </summary>
    public abstract string AppTitle { get; }

    // --- Пробросы свойств для биндинга ---

    public ReadOnlyObservableCollection<AvalonDocumentViewModel> Documents => mDockWindowService.Documents;
    public AvalonDocumentViewModel? ActiveDocument => mDockWindowService.ActiveDocument;
    public ObservableCollection<AvalonToolboxViewModel> Anchorables => mToolboxService.Anchorables;

    // --- Помощники для наследников ---

    /// <summary>
    /// Зарегистрировать панели приложения. Вызывать в конструкторе наследника —
    /// до восстановления workspace (окно ещё не показано).
    /// </summary>
    protected void RegisterTools(params Type[] viewModelTypes)
    {
        foreach (Type viewModelType in viewModelTypes)
            mToolboxService.Register(viewModelType);
    }

    // --- Жизненный цикл ---

    public void OnWindowLoaded(Window window) => mPersistenceService.Restore(window);

    public void OnWindowClosed(Window window) => mPersistenceService.Save(window);

    // --- Обработчики ---

    private void OnDocumentPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IDockWindowService.ActiveDocument))
        {
            OnPropertyChanged(nameof(ActiveDocument));

            SaveFileCommand.NotifyCanExecuteChanged();
            CloseDocumentCommand.NotifyCanExecuteChanged();
        }
    }

    private void ThemePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(mThemeService.CurrentTheme))
            return;

        string? currentName = mThemeService.CurrentTheme?.Name;

        foreach (MenuItemViewModel item in ThemesMenuItems)
            item.IsChecked = string.Equals(item.CommandParameter as string, currentName, StringComparison.OrdinalIgnoreCase);

        mLogService.LogInformation($"Тема изменена: {currentName}");
    }

    // --- Команды ---

    [RelayCommand(CanExecute = nameof(CanSaveOrClose))]
    private void SaveFile()
    {
        ActiveDocument?.SaveToFile();
    }

    [RelayCommand(CanExecute = nameof(CanSaveOrClose))]
    private void CloseDocument()
    {
        if (ActiveDocument != null)
            mDockWindowService.CloseDocument(ActiveDocument);
    }

    private bool CanSaveOrClose() => ActiveDocument is not null;

    [RelayCommand]
    private void OpenSettings()
    {
        mMessenger.Send(new OpenSettingsMessage());
    }

    [RelayCommand]
    private void Exit() => Application.Current.Shutdown();

    [RelayCommand]
    private void SetTheme(string? themeName)
    {
        if (string.IsNullOrEmpty(themeName))
            return;

        mThemeService.ApplyTheme(themeName);
    }
}
