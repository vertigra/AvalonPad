using AvalonPad.Core.AvalonDock.Model;
using AvalonPad.Core.AvalonDock.ViewModels;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.ComponentModel;
using System.Diagnostics;

namespace AvalonPad.Shell.ViewModels;

/// <summary>
/// Переиспользуемый документ «веб-браузер» — базовый тип документа в Shell
/// (сценарий 6.1 в docs/architecture.md). Не содержит знаний о предметной
/// области приложений, поэтому живёт в базе: приложение берёт его готовым
/// (DataTemplate + каталог документов + пункт меню) и настраивает под себя
/// (HomeUrl, подписка на OpenInNewTabRequested).
///
/// Контракт наследования тот же, что у любых документов: наследует
/// AvalonDocumentViewModel (ConfirmClose не переопределяется — закрывается
/// без подтверждения) и IPersistableDocument (URL вкладки сохраняется в
/// workspace.json в поле Content и восстанавливается при запуске).
///
/// Управление веб-контролом — через мост IBrowserNavigator: VM не знает
/// про WebView2, вид (BrowserView) подставляет себя в Navigator.
/// </summary>
public partial class BrowserDocumentViewModel : AvalonDocumentViewModel, IPersistableDocument
{
    /// <summary>Домашняя страница новой вкладки по умолчанию.</summary>
    public const string DefaultHomeUrl = "https://www.bing.com";

    private IBrowserNavigator? mNavigator;

    public BrowserDocumentViewModel()
    {
        Title = "Новая вкладка";
        ToolTip = DefaultHomeUrl;
        Url = DefaultHomeUrl;
        AddressText = DefaultHomeUrl;
    }

    /// <summary>
    /// Стартовая страница этой вкладки. Приложение может задать свою
    /// при создании документа; при восстановлении из workspace не меняется.
    /// </summary>
    [Description("Стартовая страница вкладки (домашняя)")]
    public string HomeUrl { get; set; } = DefaultHomeUrl;

    /// <summary>
    /// Мост к веб-контролу. Устанавливается BrowserView после инициализации
    /// WebView2; до этого команды навигации недоступны.
    /// </summary>
    public IBrowserNavigator? Navigator
    {
        get => mNavigator;
        set
        {
            if (SetProperty(ref mNavigator, value))
            {
                GoBackCommand.NotifyCanExecuteChanged();
                GoForwardCommand.NotifyCanExecuteChanged();
                ReloadCommand.NotifyCanExecuteChanged();
            }
        }
    }

    /// <summary>Текущий адрес страницы (синхронизируется видом из WebView2).
    /// Правка через панель не выполняет навигацию — переход в адресной строке вкладки.</summary>
    [ReadOnly(true)]
    [ObservableProperty]
    public partial string Url { get; set; }

    /// <summary>Содержимое адресной строки (то, что пользователь видит и правит).
    /// В панели «Свойства» не показывается — дублирует Url, редактируется там.</summary>
    [Browsable(false)]
    [ObservableProperty]
    public partial string AddressText { get; set; }

    /// <summary>Есть ли страница в истории назад. Управляется видом (WebView2).</summary>
    [ReadOnly(true)]
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GoBackCommand))]
    public partial bool CanGoBack { get; set; }

    /// <summary>Есть ли страница в истории вперёд. Управляется видом (WebView2).</summary>
    [ReadOnly(true)]
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GoForwardCommand))]
    public partial bool CanGoForward { get; set; }

    /// <summary>Идёт загрузка страницы. Управляется видом (WebView2).</summary>
    [ReadOnly(true)]
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StopCommand))]
    public partial bool IsLoading { get; set; }

    /// <summary>
    /// Ссылки target="_blank" (NewWindowRequested) не открывают внешнее окно:
    /// событие уходит приложению, и оно решает — новая вкладка, панель и т.д.
    /// </summary>
    public event EventHandler<string>? OpenInNewTabRequested;

    /// <summary>
    /// Начальная навигация вкладки: восстановленный Url или HomeUrl.
    /// Вызывается BrowserView после инициализации WebView2. Повторно
    /// пересозданный вид не перезагружает страницу, если контрол уже на ней.
    /// </summary>
    public void BeginNavigation()
    {
        if (mNavigator is null)
            return;

        string target = string.IsNullOrWhiteSpace(Url) ? HomeUrl : Url;

        if (string.Equals(mNavigator.CurrentUrl, target, StringComparison.Ordinal))
            return;

        AddressText = target;
        NavigateTo(target);
    }

    // --- Вызывается видом при событиях WebView2 ---

    /// <summary>Вид проставляет статус загрузки и готовность истории навигации.</summary>
    internal void OnNavigationStateChanged(bool isLoading, bool canGoBack, bool canGoForward)
    {
        IsLoading = isLoading;
        CanGoBack = canGoBack;
        CanGoForward = canGoForward;
    }

    /// <summary>Адрес сменился (в т.ч. SPA-переходы без перезагрузки страницы).</summary>
    internal void OnSourceChanged(string? url)
    {
        if (string.IsNullOrEmpty(url))
            return;

        Url = url;
        AddressText = url;
        ToolTip = url;
    }

    internal void RaiseOpenInNewTab(string url) => OpenInNewTabRequested?.Invoke(this, url);

    // --- Команды (панель инструментов вида) ---

    [RelayCommand]
    private void Go() => NavigateTo(AddressText);

    [RelayCommand(CanExecute = nameof(HasNavigator))]
    private void GoHome() => NavigateTo(HomeUrl);

    [RelayCommand(CanExecute = nameof(CanGoBackInternal))]
    private void GoBack() => mNavigator?.GoBack();

    [RelayCommand(CanExecute = nameof(CanGoForwardInternal))]
    private void GoForward() => mNavigator?.GoForward();

    [RelayCommand(CanExecute = nameof(HasNavigator))]
    private void Reload() => mNavigator?.Reload();

    [RelayCommand(CanExecute = nameof(IsLoadingInternal))]
    private void Stop() => mNavigator?.Stop();

    [RelayCommand]
    private void OpenExternal()
    {
        if (string.IsNullOrWhiteSpace(Url))
            return;

        try
        {
            // shell-execute: откроется системный браузер по умолчанию.
            // VM сознательно без сервисов (она — базовый тип Shell), поэтому
            // редкий сбой запуска внешнего браузера не логируется и не критичен.
            Process.Start(new ProcessStartInfo(Url) { UseShellExecute = true });
        }
        catch (Exception)
        {
            // Нет системного обработчика URL — просто ничего не делаем.
        }
    }

    // --- CanExecute ---

    private bool HasNavigator() => mNavigator is not null;
    private bool CanGoBackInternal() => mNavigator is not null && CanGoBack;
    private bool CanGoForwardInternal() => mNavigator is not null && CanGoForward;
    private bool IsLoadingInternal() => IsLoading;

    /// <summary>Навигация с поправкой ввода: без схемы — добавить https://.</summary>
    private void NavigateTo(string? url)
    {
        if (mNavigator is null || string.IsNullOrWhiteSpace(url))
            return;

        string trimmed = url.Trim();

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out Uri? uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            trimmed = $"{Uri.UriSchemeHttps}://{trimmed}";
        }

        mNavigator.Navigate(trimmed);
    }

    // --- IPersistableDocument: вкладка восстанавливается со своим URL ---

    public void SaveState(WorkspaceDocument state)
    {
        // URL вкладки хранится в поле Content (FilePath занят файловыми документами).
        state.Content = string.IsNullOrWhiteSpace(Url) ? HomeUrl : Url;
    }

    public void LoadState(WorkspaceDocument state)
    {
        ContentId = state.ContentId;
        Title = string.IsNullOrWhiteSpace(state.Title) ? "Новая вкладка" : state.Title;
        Url = string.IsNullOrWhiteSpace(state.Content) ? HomeUrl : state.Content;
        AddressText = Url;
        ToolTip = Url;
    }
}
