using AvalonPad.Shell.ViewModels;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using System;
using System.Threading.Tasks;

namespace AvalonPad.Shell.Views;

/// <summary>
/// Адаптер WebView2 ↔ BrowserDocumentViewModel: реализует IBrowserNavigator
/// (команды VM → контрол) и транслирует события контрола обратно в VM
/// (заголовок страницы, адрес, состояние навигации, target="_blank").
/// Вынесен из code-behind BrowserView, чтобы собственный вид браузера
/// приложения (AdamPadBrowserView, п. 6.7 в docs/architecture.md)
/// переиспользовал мост, а не копировал его: предметных знаний здесь нет,
/// поэтому адаптер живёт в Shell.
///
/// Жизненный цикл: вид создаёт адаптер над своим контролом WebView2 один раз
/// (в конструкторе), далее SetViewModel при смене DataContext и
/// InitializeAsync в Loaded (инициализация контрола, однократная подписка
/// на события, старт навигации через BeginNavigation).
/// </summary>
public sealed class WebView2Navigator : IBrowserNavigator
{
    private readonly WebView2 mWebView;
    private BrowserDocumentViewModel? mViewModel;
    private bool mEventsAttached;

    public WebView2Navigator(WebView2 webView) => mWebView = webView;

    /// <summary>
    /// Подставить VM. Вызывается видом при смене DataContext; если контрол
    /// уже инициализирован (вид пересоздан AvalonDock) — сразу подставляем
    /// себя новым VM в качестве моста.
    /// </summary>
    public void SetViewModel(BrowserDocumentViewModel? viewModel)
    {
        mViewModel = viewModel;

        if (mViewModel is not null && mEventsAttached)
            mViewModel.Navigator = this;
    }

    /// <summary>
    /// Инициализация контрола и старт навигации. false — VM не подставлена
    /// или Evergreen Runtime не установлен: вкладка остаётся пустой
    /// (Navigator не задан, команды навигации неактивны), приложение не
    /// падает. См. п. 8 «Подводные камни» в docs/architecture.md.
    /// </summary>
    public async Task<bool> InitializeAsync()
    {
        if (mViewModel is null)
            return false;

        if (mWebView.CoreWebView2 is null)
        {
            try
            {
                await mWebView.EnsureCoreWebView2Async();
            }
            catch (Exception)
            {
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

        mViewModel.Navigator = this;
        mViewModel.BeginNavigation();
        return true;
    }

    // --- События WebView2 → VM ---

    private void OnDocumentTitleChanged(object? sender, object e)
    {
        if (mViewModel is null || mWebView.CoreWebView2 is null)
            return;

        mViewModel.Title = mWebView.CoreWebView2.DocumentTitle;
        mViewModel.ToolTip = mWebView.Source?.ToString() ?? string.Empty;
    }

    private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        mViewModel?.OnNavigationStateChanged(isLoading: true, mWebView.CanGoBack, mWebView.CanGoForward);
    }

    private void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        mViewModel?.OnNavigationStateChanged(isLoading: false, mWebView.CanGoBack, mWebView.CanGoForward);
    }

    private void OnSourceChanged(object? sender, CoreWebView2SourceChangedEventArgs e)
    {
        // AddressText перезаписывается фактическим URL; редкий конфликт
        // с ручным вводом адреса не критичен — Enter всё равно перейдёт.
        mViewModel?.OnSourceChanged(mWebView.Source?.ToString());
    }

    private void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        // target="_blank" — не внешнее окно, а событие VM: приложение решает
        // само (например, открывает новую вкладку браузера, как AdamPad).
        e.Handled = true;
        mViewModel?.RaiseOpenInNewTab(e.Uri);
    }

    // --- IBrowserNavigator: команды VM → WebView2 ---

    public string? CurrentUrl => mWebView.Source?.ToString();

    public void Navigate(string url) => mWebView.Source = new Uri(url);

    public void GoBack() => mWebView.GoBack();

    public void GoForward() => mWebView.GoForward();

    public void Reload() => mWebView.Reload();

    public void Stop() => mWebView.Stop();
}
