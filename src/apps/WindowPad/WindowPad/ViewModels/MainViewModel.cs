using AvalonPad.Core.AvalonDock.Services;
using AvalonPad.Core.Services;
using AvalonPad.Core.Services.AvalonDock;
using AvalonPad.Shell.Services;
using AvalonPad.Shell.ViewModels;
using WindowPad.Factories;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using System;
using System.Collections.ObjectModel;
using System.Linq;

namespace WindowPad.ViewModels;

/// <summary>
/// Главная ViewModel WindowPad — своя для приложения, наследует базу оболочки.
/// Здесь всё знание о содержимом WindowPad: панели, пункты меню, команды
/// редактора. Раньше это раздавалось оболочке через IAppModule — теперь
/// Shell вызывает этот класс напрямую через DI (наследование вместо контракта).
/// </summary>
public sealed partial class MainViewModel : BaseMainViewModel
{
    private readonly IEditorTabViewModelFactory mEditorFactory;
    private readonly IFileService mFileService;
    private readonly IDockWindowService mDockWindowService;
    private readonly IToolboxService mToolboxService;
    private readonly ILogService<MainViewModel> mLogService;
    private readonly IDialogService mDialogService;

    public MainViewModel(
        IToolboxService toolboxService,
        IThemeService themeService,
        IDockWindowService dockWindowService,
        IPersistenceService persistenceService,
        ILogService<BaseMainViewModel> logService,
        IMessenger messenger,
        IEditorTabViewModelFactory editorFactory,
        IFileService fileService,
        IDialogService dialogService,
        ILogService<MainViewModel> typedLogService)
        : base(toolboxService, themeService, dockWindowService, persistenceService, logService, messenger)
    {
        mEditorFactory = editorFactory;
        mFileService = fileService;
        mDockWindowService = dockWindowService;
        mToolboxService = toolboxService;
        mLogService = typedLogService;
        mDialogService = dialogService;

        // Панели WindowPad (до восстановления workspace)
        RegisterTools(typeof(BasePropertiesToolboxViewModel), typeof(BaseOutputToolboxViewModel));
    }

    public override string AppTitle => "WindowPad";

    protected override void AppendStandardFileItems(ObservableCollection<MenuItemViewModel> fileMenuItems)
    {
        // Файл: пункты приложения, затем стандартные пункты Shell. Меню
        // собирается в конструкторе базы (BuildAppMenuItems): пункты приложения
        // добавляются в переопределениях Append*, не в конструкторе — иначе
        // стандартные пункты базы встают выше и дублируются при вызове base
        fileMenuItems.Add(new MenuItemViewModel("Новый документ", NewDocumentCommand, "Ctrl+N"));
        fileMenuItems.Add(new MenuItemViewModel("Открыть файл...", OpenFileCommand, "Ctrl+O"));

        base.AppendStandardFileItems(fileMenuItems);
    }

    protected override void AppendStandardToolsItems(ObservableCollection<MenuItemViewModel> toolsMenuItems)
    {
        // Панели инструментов
        toolsMenuItems.Add(new MenuItemViewModel("Свойства", TogglePropertiesCommand));
        toolsMenuItems.Add(new MenuItemViewModel("Вывод", ToggleOutputCommand));

        base.AppendStandardToolsItems(toolsMenuItems);
    }

    [RelayCommand]
    private void NewDocument()
    {
        var doc = mEditorFactory.CreateNew("Новый документ", $"Содержимое документа.\r\nСоздан: {DateTime.Now:G}");

        mDockWindowService.OpenDocument(doc);
        mDockWindowService.ActivateDocument(doc);

        mLogService.LogInformation($"Открыт документ: {doc.Title}");
    }

    [RelayCommand]
    private void OpenFile()
    {
        var path = mFileService.ShowOpenDialog();

        if (path is null)
            return;

        // Ищем среди открытых документов, приводя к EditorTabViewModel
        var existing = mDockWindowService.Documents.OfType<EditorTabViewModel>().FirstOrDefault(d => d.FilePath == path);

        if (existing != null)
        {
            // Если уже открыт — активируем через сервис
            mDockWindowService.ActivateDocument(existing);
            mLogService.LogInformation($"Активирован существующий: {path}");
            return;
        }

        try
        {
            EditorTabViewModel doc = mEditorFactory.CreateFromFile(path);

            mDockWindowService.OpenDocument(doc);
            mDockWindowService.ActivateDocument(doc);

            mLogService.LogInformation($"Открыт файл: {path}");
        }
        catch (Exception ex)
        {
            mLogService.LogError("Не удалось открыть файл", ex);
            mDialogService.ShowInformation($"Не удалось открыть файл: {ex.Message}", "Ошибка");
        }
    }

    [RelayCommand]
    private void ToggleProperties() => mToolboxService.Toggle<BasePropertiesToolboxViewModel>();

    [RelayCommand]
    private void ToggleOutput() => mToolboxService.Toggle<BaseOutputToolboxViewModel>();
}
