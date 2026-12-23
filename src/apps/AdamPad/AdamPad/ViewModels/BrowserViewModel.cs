using AvalonPad.Core.AvalonDock.Services;
using AvalonPad.Core.Services;
using AvalonPad.Shell.Services;
using AvalonPad.Shell.ViewModels;

namespace AdamPad.ViewModels;

/// <summary>
/// Вкладка браузера AdamPad — наследник базового документа-браузера Shell
/// (<see cref="BaseBrowserViewModel"/>, docs/architecture.md, п. 6.7).
/// База ничего не знает о приложении: предметная политика вкладки живёт
/// здесь — та же схема, что у панели «Свойства» (пп. 6.5–6.6).
///
/// Политика AdamPad: ссылки target="_blank" (событие
/// <see cref="BaseBrowserViewModel.OpenInNewTabRequested"/>) открываются
/// НОВОЙ вкладкой этого же типа через каталог (п. 6.4, без new). Подписка
/// ставится в конструкторе, поэтому работает и для вкладок, восстановленных
/// из workspace.json, — раньше подписку ставил только MainViewModel, и у
/// восстановленных вкладок target="_blank" ничего не открывал.
///
/// Вид — базовый BrowserView Shell со своей панелью навигации в слоте
/// NavigationPanel (AdamPadBrowserView, пп. 6.7 и 6.11); вернуть стандартную
/// панель — убрать содержимое слота. ContentId наследуется от базы,
/// поэтому сохранённые layout/workspace продолжают подхватывать вкладки
/// без изменений.
/// </summary>
public sealed class BrowserViewModel : BaseBrowserViewModel
{
    private readonly IDockWindowService mDockWindowService;
    private readonly IDocumentsFactory mDocumentCatalog;
    private readonly ILogService<BrowserViewModel> mLogService;

    public BrowserViewModel(IBrowserNavigatorService navigator, IDockWindowService dockWindowService, IDocumentsFactory documentCatalog, ILogService<BrowserViewModel> logService) : base(navigator)
    {
        mDockWindowService = dockWindowService;
        mDocumentCatalog = documentCatalog;
        mLogService = logService;

        OpenInNewTabRequested += OnOpenInNewTabRequested;
    }

    private void OnOpenInNewTabRequested(object? sender, string url)
    {
        // Новая вкладка того же типа через каталог — единый путь создания
        // документов (п. 6.4). Запрошенный адрес записывается и в StartUrl,
        // и в CurrentUrl: BeginNavigation ведёт на непустой CurrentUrl
        // (StartUrl — запасной адрес пустой вкладки), поэтому вкладка сразу
        // идёт на запрошенную страницу, а не на стартовую базового типа.
        BrowserViewModel tab = mDocumentCatalog.Create<BrowserViewModel>();

        tab.StartUrl = url;
        tab.CurrentUrl = url;

        mDockWindowService.OpenDocument(tab);
        mDockWindowService.ActivateDocument(tab);

        mLogService.LogInformation($"Открыта вкладка браузера: {url}");
    }
}
