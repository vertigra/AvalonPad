using AvalonPad.Core.AvalonDock.Services;
using AvalonPad.Core.Services;
using AvalonPad.Shell.Services;
using AvalonPad.Shell.ViewModels;

namespace AdamPad.ViewModels;

/// <summary>
/// Вкладка браузера AdamPad — наследник базового документа-браузера Shell
/// (<see cref="BrowserDocumentViewModel"/>, docs/architecture.md, п. 6.7).
/// База ничего не знает о приложении: предметная политика вкладки живёт
/// здесь — та же схема, что у панели «Свойства» (пп. 6.5–6.6).
///
/// Политика AdamPad: ссылки target="_blank" (событие
/// <see cref="BrowserDocumentViewModel.OpenInNewTabRequested"/>) открываются
/// НОВОЙ вкладкой этого же типа через каталог (п. 6.4, без new). Подписка
/// ставится в конструкторе, поэтому работает и для вкладок, восстановленных
/// из workspace.json, — раньше подписку ставил только MainViewModel, и у
/// восстановленных вкладок target="_blank" ничего не открывал.
///
/// Вид — собственный UserControl приложения AdamPadBrowserView: DataTemplate
/// по типу наследника в App.xaml указывает на него (полное переопределение
/// разметки, как у панели — п. 6.6); вернуть базовую разметку — заменить вид
/// в шаблоне на BrowserView Shell (биндинги совпадают, VM — наследник).
/// ContentId наследуется от базы, поэтому сохранённые layout/workspace
/// продолжают подхватывать вкладки без изменений.
/// </summary>
public sealed class AdamPadBrowserDocumentViewModel : BrowserDocumentViewModel
{
    private readonly IDockWindowService mDockWindowService;
    private readonly IDocumentCatalog mDocumentCatalog;
    private readonly ILogService<AdamPadBrowserDocumentViewModel> mLogService;

    public AdamPadBrowserDocumentViewModel(
        WebView2Navigator navigator,
        IDockWindowService dockWindowService,
        IDocumentCatalog documentCatalog,
        ILogService<AdamPadBrowserDocumentViewModel> logService)
        : base(navigator)
    {
        mDockWindowService = dockWindowService;
        mDocumentCatalog = documentCatalog;
        mLogService = logService;

        OpenInNewTabRequested += OnOpenInNewTabRequested;
    }

    private void OnOpenInNewTabRequested(object? sender, string url)
    {
        // Новая вкладка того же типа через каталог — единый путь создания
        // документов (п. 6.4). Запрошенный адрес записывается и в HomeUrl,
        // и в Url: BeginNavigation ведёт на непустой Url (HomeUrl — запасной
        // адрес пустой вкладки), поэтому вкладка сразу идёт на запрошенную
        // страницу, а не на стартовую базового типа.
        AdamPadBrowserDocumentViewModel tab = mDocumentCatalog.Create<AdamPadBrowserDocumentViewModel>();

        tab.HomeUrl = url;
        tab.Url = url;

        mDockWindowService.OpenDocument(tab);
        mDockWindowService.ActivateDocument(tab);

        mLogService.LogInformation($"Открыта вкладка браузера: {url}");
    }
}
