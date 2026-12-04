using AdamPad.Factories;
using AvalonPad.Core.AvalonDock.Services;
using AvalonPad.Core.Services;
using AvalonPad.Core.Services.AvalonDock;
using AvalonPad.Shell.Services;
using AvalonPad.Shell.ViewModels;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using System;
using System.Linq;
using System.Reflection.Metadata;

namespace AdamPad.ViewModels;

/// <summary>
/// Главная ViewModel AdamPad — своя для приложения, наследует базу оболочки.
/// Здесь всё знание о содержимом AdamPad: панели, пункты меню, команды
/// редактора. Раньше это раздавалось оболочке через IAppModule — теперь
/// Shell вызывает этот класс напрямую через DI (наследование вместо контракта).
/// </summary>
public sealed partial class MainViewModel : MainViewModelBase
{
    //private readonly IEditorTabViewModelFactory mEditorFactory;
    private readonly IFileService mFileService;
    private readonly IDockWindowService mDockWindowService;
    private readonly IToolboxService mToolboxService;
    private readonly ILogService<MainViewModel> mLogService;
    private readonly IDialogService mDialogService;
    private readonly IDocumentCatalog mDocumentCatalog;

    public MainViewModel(
        IToolboxService toolboxService,
        IThemeService themeService,
        IDockWindowService dockWindowService,
        IPersistenceService persistenceService,
        ILogService<MainViewModelBase> logService,
        IMessenger messenger,
        //IEditorTabViewModelFactory editorFactory,
        IFileService fileService,
        IDialogService dialogService,
        ILogService<MainViewModel> typedLogService,
        IDocumentCatalog documentCatalog)
        : base(toolboxService, themeService, dockWindowService, persistenceService, logService, messenger)
    {
        //mEditorFactory = editorFactory;
        mFileService = fileService;
        mDockWindowService = dockWindowService;
        mToolboxService = toolboxService;
        mLogService = typedLogService;
        mDialogService = dialogService;
        mDocumentCatalog = documentCatalog;

        // Панели AdamPad (до восстановления workspace): «Свойства» — свой
        // наследник базовой панели Shell с предметными строками приложения
        RegisterTools(typeof(AdamPadPropertiesToolboxViewModel), typeof(OutputToolboxViewModel));

        // Файл: пункты приложения, затем стандартные пункты Shell
        FileMenuItems.Add(new MenuItemViewModel("Новый документ", NewDocumentCommand, "Ctrl+N"));
        FileMenuItems.Add(new MenuItemViewModel("Открыть файл...", OpenFileCommand, "Ctrl+O"));
        // Своё приложение-браузер AdamPad — наследник базового типа Shell
        // (п. 6.7): пункт меню, регистрация в DI + каталоге, DataTemplate
        FileMenuItems.Add(new MenuItemViewModel("Новая вкладка браузера", OpenBrowserTabCommand, "Ctrl+T"));
        AppendStandardFileItems();

        // Панели инструментов
        ToolsMenuItems.Add(new MenuItemViewModel("Свойства", TogglePropertiesCommand));
        ToolsMenuItems.Add(new MenuItemViewModel("Вывод", ToggleOutputCommand));
    }

    public override string AppTitle => "AdamPad";

    [RelayCommand]
    private void NewDocument()
    {
        //var doc = mEditorFactory.CreateNew("Новый документ", $"Содержимое документа.\r\nСоздан: {DateTime.Now:G}");
        var doc = mDocumentCatalog.Create<EditorTabViewModel>();
        doc.Title = "Новый документ";
        doc.Content = $"Содержимое документа.\r\nСоздан: {DateTime.Now:G}";
        doc.IsModified = false;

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
            var doc = mDocumentCatalog.Create<EditorTabViewModel>();
            doc.LoadFile(path);
            //EditorTabViewModel doc = mEditorFactory.CreateFromFile(path);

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
    private void ToggleProperties() => mToolboxService.Toggle<AdamPadPropertiesToolboxViewModel>();

    [RelayCommand]
    private void ToggleOutput() => mToolboxService.Toggle<OutputToolboxViewModel>();

    /// <summary>
    /// Открыть вкладку браузера AdamPad (наследник базового
    /// BrowserDocumentViewModel — п. 6.7). url — необязательная стартовая
    /// страница; из меню вызывается без параметра. Документ создаётся через
    /// каталог (фабрика DI), как и при восстановлении workspace — единый
    /// путь, никакого new в коде приложения. Политика target="_blank"
    /// (новая вкладка) живёт в самом наследнике — подписка в его
    /// конструкторе, поэтому MainViewModel больше не подписывается.
    /// </summary>
    [RelayCommand]
    private void OpenBrowserTab(string? url)
    {
        AdamPadBrowserDocumentViewModel doc = mDocumentCatalog.Create<AdamPadBrowserDocumentViewModel>();

        // Приложение настраивает вкладку под себя: своя стартовая страница.
        // Запрошенный адрес — и первый Url тоже: BeginNavigation ведёт на
        // непустой Url, иначе вкладка ушла бы на стартовую базового типа
        if (!string.IsNullOrWhiteSpace(url))
        {
            doc.StartUrl = url;
            doc.CurrentUrl = url;
        }

        mDockWindowService.OpenDocument(doc);
        mDockWindowService.ActivateDocument(doc);

        mLogService.LogInformation($"Открыта вкладка браузера: {doc.StartUrl}");
    }
}
