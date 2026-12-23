using AvalonPad.Shell.ViewModels;
using Microsoft.Extensions.Logging;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using System.IO;
using System.Runtime.CompilerServices;

namespace AvalonPad.Shell.Services;

/// <summary>
/// Мост между BaseBrowserViewModel и веб-контролом вида (WebView2).
/// VM остаётся без зависимостей на конкретный контрол: мост — transient-
/// сервис BrowserNavigator (п. 6.8 в docs/architecture.md), контейнер
/// выдаёт его вместе с VM, вид привязывает мост к своему контролу.
/// </summary>
public interface IBrowserNavigatorService
{
    /// <summary>
    /// Текущий адрес контрола (или null, если ещё не выполнялась навигация).
    /// </summary>
    string? CurrentUrl { get; }

    /// <summary>
    /// Перейти по адресу.
    /// </summary>
    void Navigate(string url);

    /// <summary>
    /// Подставить VM. Вызывается конструктором VM сразу после создания пары
    /// «VM + мост»; подключение задним числом больше не требуется.
    /// </summary>
    void SetViewModel(BaseBrowserViewModel viewModel);

    void GoBack();
    void GoForward();
    void Reload();
    void Stop();
}


/// <summary>
/// Мост WebView2 ↔ BaseBrowserViewModel: реализует IBrowserNavigator
/// (команды VM → контрол) и транслирует события контрола обратно в VM
/// (заголовок страницы, адрес, состояние навигации, target="_blank").
/// Предметных знаний здесь нет, поэтому мост живёт в Shell и подходит
/// любому виду браузера — базовому BrowserView и собственным видам
/// приложений (AdamPadBrowserView, п. 6.7 в docs/architecture.md).
///
/// Жизненный цикл (п. 6.8 в docs/architecture.md): transient-сервис DI.
/// Контейнер создаёт мост вместе с VM: конструктор VM принимает его
/// параметром и сразу подставляет себя (SetViewModel) — пара VM ↔ мост
/// связана с рождения и живёт и умирает вместе (у каждой вкладки своя
/// пара, общие экземпляры исключены). Вид лишь привязывает мост к своему
/// контролу: Attach(WebView) и InitializeAsync в Loaded; при пересоздании
/// вида AvalonDock контрол новый — Attach перезапускает подписку на события,
/// VM при этом сохраняется.
///
/// До Attach контрол не привязан: команды IBrowserNavigator — безопасные
/// no-op, вкладка не падает.
/// </summary>
public sealed partial class BrowserNavigatorService : IBrowserNavigatorService
{
    private readonly ILogger<BrowserNavigatorService> mLogger;
    private WebView2? mWebView;
    private BaseBrowserViewModel? mViewModel;
    private bool mEventsAttached;

    /// <summary>
    /// Общая среда WebView2 на процесс (п. 4.7 code-review.md): один
    /// CoreWebView2Environment и одна явная папка данных пользователя на все
    /// вкладки. Без неё каждый контрол WebView2 строит свою среду против
    /// папки по умолчанию (каталог exe, часто недоступный на запись):
    /// медленная инициализация каждой вкладки и конкуренция за папку между
    /// вкладками. Явная UDF — предсказуемое место данных и быстрый старт
    /// последующих вкладок (разделение среды по документации WebView2:
    /// все контролы приложения указывают на одну UDF).
    /// </summary>
    private static CoreWebView2Environment? mEnvironment;

    public BrowserNavigatorService(ILogger<BrowserNavigatorService> logger)
    {
        mLogger = logger;
    }

    /// <summary>
    /// Ленивая общая среда: создаётся один раз на процесс, все контролы
    /// получают её через EnsureCoreWebView2Async(environment). Сбой создания
    /// не кэшируется — следующая вкладка повторит попытку (Runtime мог
    /// появиться или папка освободиться).
    /// </summary>
    private static async Task<CoreWebView2Environment> GetEnvironmentAsync()
    {
        if (mEnvironment is not null)
            return mEnvironment;

        string userDataFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AvalonPad",
            "WebView2");

        CoreWebView2Environment environment = await CoreWebView2Environment.CreateAsync(userDataFolder: userDataFolder);
        mEnvironment = environment;
        return environment;
    }

    /// <summary>
    /// Подставить VM. Вызывается конструктором VM сразу после создания пары
    /// «VM + мост»; подключение задним числом больше не требуется.
    /// </summary>
    public void SetViewModel(BaseBrowserViewModel viewModel) => mViewModel = viewModel;

    /// <summary>
    /// Привязать мост к контролу WebView2 конкретного вида. Вызывается видом
    /// в Loaded; если AvalonDock пересоздал вид — контрол новый, подписка на
    /// события выполняется заново, VM сохраняется.
    /// </summary>
    public void Attach(WebView2 webView)
    {
        if (ReferenceEquals(mWebView, webView))
            return;

        mWebView = webView;
        mEventsAttached = false; // новый контрол — подписка на его события заново
    }

    /// <summary>
    /// Инициализация контрола и старт навигации. false — контрол не привязан,
    /// VM не подставлена или Evergreen Runtime не установлен: вкладка
    /// остаётся пустой, приложение не падает. См. п. 8 «Подводные камни»
    /// в docs/architecture.md.
    /// </summary>
    public async Task<bool> InitializeAsync()
    {
        if (mWebView is null || mViewModel is null)
            return false;

        if (mWebView.CoreWebView2 is null)
        {
            try
            {
                // Общая среда процесса: повторная инициализация вкладки
                // (пересоздание вида AvalonDock) и новые вкладки стартуют
                // быстро, без конкуренции за папку данных.
                await mWebView.EnsureCoreWebView2Async(await GetEnvironmentAsync());
            }
            catch (Exception ex)
            {
                LogInitializationError(ex);
                return false;
            }
        }

        CoreWebView2? core = mWebView.CoreWebView2;

        if (core is null)
            return false;

        if (!mEventsAttached)
        {
            // События контрола → свойства VM. Подписка один раз на жизнь контрола.
            core.DocumentTitleChanged += OnDocumentTitleChanged;
            core.NewWindowRequested += OnNewWindowRequested;

            mWebView.NavigationStarting += OnNavigationStarting;
            mWebView.NavigationCompleted += OnNavigationCompleted;
            mWebView.SourceChanged += OnSourceChanged;

            mEventsAttached = true;
        }

        LogBrowserInitialized(core.Environment.BrowserVersionString);

        mViewModel.BeginNavigation();
        return true;
    }

    // --- События WebView2 → VM ---

    private void OnDocumentTitleChanged(object? sender, object e)
    {
        if (mViewModel is null || mWebView?.CoreWebView2 is null)
            return;

        mViewModel.Title = mWebView.CoreWebView2.DocumentTitle;
        mViewModel.ToolTip = mWebView.Source?.ToString() ?? string.Empty;
    }

    private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        mViewModel?.OnNavigationStateChanged(isLoading: true, mWebView?.CanGoBack ?? false, mWebView?.CanGoForward ?? false);
    }

    private void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        mViewModel?.OnNavigationStateChanged(isLoading: false, mWebView?.CanGoBack ?? false, mWebView?.CanGoForward ?? false);
    }

    private void OnSourceChanged(object? sender, CoreWebView2SourceChangedEventArgs e)
    {
        // AddressText перезаписывается фактическим URL; редкий конфликт
        // с ручным вводом адреса не критичен — Enter всё равно перейдёт.
        mViewModel?.OnSourceChanged(mWebView?.Source?.ToString());
    }

    private void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        // target="_blank" — не внешнее окно, а событие VM: приложение решает
        // само (например, открывает новую вкладку браузера, как AdamPad).
        e.Handled = true;
        mViewModel?.RaiseOpenInNewTab(e.Uri);
    }

    // --- IBrowserNavigator: команды VM → WebView2 (до Attach — no-op) ---

    public string? CurrentUrl => mWebView?.Source?.ToString();

    public void Navigate(string url) 
    {
        try
        {
            if (mWebView is not null)
            {
                mWebView.Source = new Uri(url);
            }
        }
        catch(Exception ex)
        {
            LogNavigationError(ex, url);
        }
        
    }

    public void GoBack() 
    {
        try
        {
            mWebView?.GoBack();
        }
        catch (Exception ex)
        {
            LogNavigationError(ex);
        }
    }
    

    public void GoForward() 
    {
        try
        {
            mWebView?.GoForward();
        }
        catch (Exception ex)
        {
            LogNavigationError(ex);
        }
    }

    public void Reload()
    {
        try
        {
            mWebView?.Reload();
        }
        catch (Exception ex)
        {
            LogNavigationError(ex);
        }
    }

    public void Stop() 
    {
        try
        {
            mWebView?.Stop();
        }
        catch (Exception ex)
        {
            LogNavigationError(ex);
        }
    }

    [LoggerMessage(
       Level = LogLevel.Error,
       EventId = 100,
       Message = "Navigation error in {Operation} (URL: {Url}): {Message}")]
    private static partial void NavigationError(ILogger logger, string operation, string? url, string message, Exception ex);

    private void LogNavigationError(
        Exception ex,
        string? url = null,
        [CallerMemberName] string operation = "") => NavigationError(mLogger, operation, url ?? CurrentUrl ?? "none", ex.Message, ex);

    [LoggerMessage(
        Level = LogLevel.Error,
        EventId = 101,
        Message = "WebView2 initialization failed: {Message}")]

    private static partial void InitializationError(ILogger logger, string message, Exception ex);

    private void LogInitializationError(Exception ex) => InitializationError(mLogger, ex.Message, ex);

    [LoggerMessage(
        Level = LogLevel.Debug,
        EventId = 102,
        Message = "WebView2 initialized (Runtime version: {Version})")]
    private static partial void BrowserInitialized(ILogger logger, string version);

    private void LogBrowserInitialized(string version) => BrowserInitialized(mLogger, version);
}
