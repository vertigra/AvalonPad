using AvalonPad.Core.AvalonDock.Services;
using AvalonPad.Core.Services;
using AvalonPad.Core.Services.AvalonDock;
using AvalonPad.Shell.ViewModels;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using System;
using System.Collections.ObjectModel;
using System.Linq;

namespace AdamPad.ViewModels;

/// <summary>
/// Главная ViewModel AdamPad — своя для приложения, наследует базу оболочки.
/// Здесь всё знание о содержимом AdamPad: панели, пункты меню, команды
/// редактора. Раньше это раздавалось оболочке через IAppModule — теперь
/// Shell вызывает этот класс напрямую через DI (наследование вместо контракта).
/// </summary>
public sealed partial class MainViewModel : BaseMainViewModel
{
    private readonly IFileService mFileService;
    private readonly IDockWindowService mDockWindowService;
    private readonly IToolboxService mToolboxService;
    private readonly ILogService<MainViewModel> mLogService;
    private readonly IDialogService mDialogService;
    private readonly IDocumentsFactory mDocumentsFactory;

    public MainViewModel(
        IToolboxService toolboxService,
        IThemeService themeService,
        IDockWindowService dockWindowService,
        IPersistenceService persistenceService,
        ILogService<BaseMainViewModel> logService,
        IMessenger messenger,
        IFileService fileService,
        IDialogService dialogService,
        ILogService<MainViewModel> typedLogService,
        IDocumentsFactory documentFactory) : base(toolboxService, themeService, dockWindowService, persistenceService, logService, messenger)
    {
        mFileService = fileService;
        mDockWindowService = dockWindowService;
        mToolboxService = toolboxService;
        mLogService = typedLogService;
        mDialogService = dialogService;
        mDocumentsFactory = documentFactory;

        // Панели AdamPad (до восстановления workspace): «Свойства» — свой
        // наследник базовой панели Shell с предметными строками приложения
        RegisterTools(typeof(AdamPadPropertiesToolboxViewModel), typeof(OutputToolboxViewModel));
    }

    public override string AppTitle => "AdamPad";

    protected override void AppendStandardFileItems(ObservableCollection<MenuItemViewModel> fileMenuItems)
    {
        // Файл: пункты приложения, затем стандартные пункты Shell
        fileMenuItems.Add(new MenuItemViewModel("Новый документ", NewDocumentCommand, "Ctrl+N"));
        fileMenuItems.Add(new MenuItemViewModel("Открыть файл...", OpenFileCommand, "Ctrl+O"));
        fileMenuItems.Add(MenuItemViewModel.Separator());

        // Своё приложение-браузер AdamPad — наследник базового типа Shell
        // (п. 6.7): пункт меню, регистрация в DI + каталоге, DataTemplate
        //FileMenuItems.Add(new MenuItemViewModel("Новая вкладка браузера", OpenBrowserTabCommand, "Ctrl+T"));

        // Сохранить, закрыть, сепаратор, выход
        base.AppendStandardFileItems(fileMenuItems);
    }

    protected override void AppendStandartToolsItems(ObservableCollection<MenuItemViewModel> toolsMenuItems)
    {
        // Панели инструментов
        toolsMenuItems.Add(new MenuItemViewModel("Свойства", TogglePropertiesCommand));
        toolsMenuItems.Add(new MenuItemViewModel("Вывод", ToggleOutputCommand));

        base.AppendStandartToolsItems(toolsMenuItems);
    }

    protected override void AppendStandartHelpItems(ObservableCollection<MenuItemViewModel> helpMenuItems)
    {
        helpMenuItems.Add(new MenuItemViewModel("О программе", OpenHelpTabCommand, "Ctrl+T", "https://github.com/vertigra/AvalonPad/blob/master/README.md"));
        
        base.AppendStandartHelpItems(helpMenuItems);
    }


    [RelayCommand]
    private void NewDocument()
    {
        var doc = mDocumentsFactory.Create<EditorTabViewModel>();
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
            var doc = mDocumentsFactory.Create<EditorTabViewModel>();
            doc.LoadFile(path);
            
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
    /// BaseBrowserViewModel — п. 6.7). url — необязательная стартовая
    /// страница; из меню вызывается без параметра. Документ создаётся через
    /// каталог (фабрика DI), как и при восстановлении workspace — единый
    /// путь, никакого new в коде приложения. Политика target="_blank"
    /// (новая вкладка) живёт в самом наследнике — подписка в его
    /// конструкторе, поэтому MainViewModel больше не подписывается.
    ///
    /// Панель навигации при открытии НЕ скрывается: вкладка открывается со
    /// стандартной панелью (пустой слот NavigationPanel). Раньше здесь стоял
    /// принудительный doc.IsNavigationPanelVisible = false — вкладка всегда
    /// открывалась без панели, и управление видимостью через панель
    /// «Свойства» выглядело сломанным. Скрыть панель — осознанное действие:
    /// флажок IsNavigationPanelVisible в панели «Свойства» или код
    /// (docs/avalonpad-navigation-panel.md, §5).
    /// </summary>
    [RelayCommand]
    private void OpenHelpTab(string? url)
    {
        BrowserViewModel doc = mDocumentsFactory.Create<BrowserViewModel>();
        doc.IsNavigationPanelVisible = false;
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
