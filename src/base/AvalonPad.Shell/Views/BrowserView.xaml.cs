using AvalonPad.Shell.ViewModels;
using Microsoft.Web.WebView2.Core;
using System;
using System.Windows;
using System.Windows.Controls;

namespace AvalonPad.Shell.Views;

/// <summary>
/// Вид документа-браузера (Shell). Code-behind — только «адаптер»:
/// реализует IBrowserNavigator (команды VM → WebView2) и транслирует
/// события WebView2 обратно в BrowserDocumentViewModel. Предметной
/// логики здесь нет — потому вид и живёт в Shell, а не в приложении.
/// </summary>
public partial class BrowserView : UserControl, IBrowserNavigator
{
    private BrowserDocumentViewModel? mViewModel;
    private bool mEventsAttached;

    public BrowserView()
    {
        InitializeComponent();

        DataContextChanged += OnDataContextChanged;
        Loaded += OnLoaded;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        mViewModel = e.NewValue as BrowserDocumentViewModel;

        // Если контрол уже инициализирован (вид пересоздан AvalonDock) —
        // сразу подставляем себя новым VM в качестве моста.
        if (mViewModel is not null && mEventsAttached)
            mViewModel.Navigator = this;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (mViewModel is null)
            return;

        CoreWebView2? core = WebView.CoreWebView2;

        if (core is null)
        {
            try
            {
                await WebView.EnsureCoreWebView2Async();
            }
            catch (Exception)
            {
                // Evergreen Runtime не установлен или недоступен — вкладка
                // остаётся пустой (Navigator не задан, команды навигации
                // неактивны), приложение не падает. См. §8 «Подводные камни»
                // в docs/architecture.md.
                return;
            }

            core = WebView.CoreWebView2;
        }

        if (core is null)
            return;

        if (!mEventsAttached)
        {
            // События контрола → свойства VM. Подписка один раз на жизнь контрола.
            core.DocumentTitleChanged += OnDocumentTitleChanged;
            core.NewWindowRequested += OnNewWindowRequested;
            WebView.NavigationStarting += OnNavigationStarting;
            WebView.NavigationCompleted += OnNavigationCompleted;
            WebView.SourceChanged += OnSourceChanged;

            mEventsAttached = true;
        }

        mViewModel.Navigator = this;
        mViewModel.BeginNavigation();
    }

    // --- События WebView2 → VM ---

    private void OnDocumentTitleChanged(object? sender, object e)
    {
        if (mViewModel is null || WebView.CoreWebView2 is null)
            return;

        mViewModel.Title = WebView.CoreWebView2.DocumentTitle;
        mViewModel.ToolTip = WebView.Source?.ToString() ?? string.Empty;
    }

    private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        mViewModel?.OnNavigationStateChanged(isLoading: true, WebView.CanGoBack, WebView.CanGoForward);
    }

    private void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        mViewModel?.OnNavigationStateChanged(isLoading: false, WebView.CanGoBack, WebView.CanGoForward);
    }

    private void OnSourceChanged(object? sender, CoreWebView2SourceChangedEventArgs e)
    {
        // AddressText перезаписывается фактическим URL; редкий конфликт
        // с ручным вводом адреса не критичен — Enter всё равно перейдёт.
        mViewModel?.OnSourceChanged(WebView.Source?.ToString());
    }

    private void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        // target="_blank" — не внешнее окно, а событие VM: приложение решает
        // само (например, открывает новую вкладку браузера, как AdamPad).
        e.Handled = true;
        mViewModel?.RaiseOpenInNewTab(e.Uri);
    }

    // --- IBrowserNavigator: команды VM → WebView2 ---

    public string? CurrentUrl => WebView.Source?.ToString();

    public void Navigate(string url) => WebView.Source = new Uri(url);

    public void GoBack() => WebView.GoBack();

    public void GoForward() => WebView.GoForward();

    public void Reload() => WebView.Reload();

    public void Stop() => WebView.Stop();
}
