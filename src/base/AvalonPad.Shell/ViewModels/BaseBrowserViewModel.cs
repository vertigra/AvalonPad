using AvalonPad.Core.AvalonDock.Model;
using AvalonPad.Core.AvalonDock.ViewModels;
using AvalonPad.Shell.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System.ComponentModel;
using System.Diagnostics;

namespace AvalonPad.Shell.ViewModels;

/// <summary>
/// Переиспользуемый документ «веб-браузер» — базовый тип документа в Shell
/// (сценарий 6.1 в docs/architecture.md). Не содержит знаний о предметной
/// области приложений, поэтому живёт в базе: приложение наследует его
/// (например, BrowserViewModel), доопределяет предметную политику вкладки
/// (подписка на OpenInNewTabRequested, своя стартовая страница) и
/// регистрирует наследника в каталоге документов.
///
/// Тип абстрактный: базовый документ напрямую не создаётся — ни new, ни
/// Create<BaseBrowserViewModel>() (фабрика отклоняет абстрактные типы,
/// п. 6.12). Прямое использование базы вместо наследника ломало вкладку:
/// рендерился базовый вид без слота приложения, а предметная политика
/// (target="_blank") отсутствовала. Вкладки из workspace.json старых
/// версий, сохранённые с именем базового типа, каталог восстанавливает
/// наследником.
///
/// Контракт наследования тот же, что у любых документов: наследует
/// AvalonDocumentViewModel (ConfirmClose не переопределяется — закрывается
/// без подтверждения) и IPersistableDocument (URL вкладки сохраняется в
/// workspace.json в поле Content и восстанавливается при запуске).
///
/// Управление веб-контролом — через мост IBrowserNavigator: VM не знает
/// про WebView2. Мост — transient-сервис BrowserNavigator (п. 6.8 в
/// docs/architecture.md): контейнер выдаёт его вместе с VM, конструктор
/// принимает его параметром; вид привязывает мост к своему контролу.
/// </summary>
public abstract partial class BaseBrowserViewModel : AvalonDocumentViewModel, IPersistableDocument
{
    /// <summary>
    /// Домашняя страница новой вкладки по умолчанию.
    /// </summary>
    private const string DefaultStartUrl = "https://www.google.com";

    /// <summary>
    /// Ссылки target="_blank" (NewWindowRequested) не открывают внешнее окно:
    /// событие уходит приложению, и оно решает — новая вкладка, панель и т.д.
    /// </summary>
    public event EventHandler<string>? OpenInNewTabRequested;

    protected BaseBrowserViewModel(IBrowserNavigatorService navigator)
    {
        Title = "Новая вкладка";
        ToolTip = DefaultStartUrl;
        CurrentUrl = DefaultStartUrl;
        AddressText = DefaultStartUrl;

        // Мост выдаётся контейнером вместе с VM (transient, п. 6.8) и
        // связывается с ней сразу; вид найдёт его через Navigator и
        // привяжет к своему контролу в Loaded.
        Navigator = navigator;
        navigator.SetViewModel(this);
    }

    /// <summary>
    /// Мост к веб-контролу. Выдаётся контейнером вместе с VM (transient-сервис
    /// BrowserNavigator, п. 6.8); вид привязывает его к своему контролу в
    /// Loaded. До привязки контрола команды навигации безопасно ничего
    /// не делают (no-op в мосте).
    /// </summary>
    public IBrowserNavigatorService Navigator { get; }

    /// <summary>
    /// Стартовая страница этой вкладки. Приложение может задать свою
    /// при создании документа; при восстановлении из workspace не меняется.
    /// </summary>
    [Browsable(false)]
    public virtual string StartUrl { get; set; } = DefaultStartUrl;


    /// <summary>
    /// Текущий адрес страницы (синхронизируется видом из WebView2).
    /// Правка через панель не выполняет навигацию — переход в адресной строке вкладки.
    /// </summary>
    [Browsable(false)]
    [ObservableProperty]
    public virtual partial string CurrentUrl { get; set; }

    /// <summary>
    /// Содержимое адресной строки (то, что пользователь видит и правит).
    /// В панели «Свойства» не показывается — дублирует Url, редактируется там.
    /// </summary>
    [Browsable(false)]
    [ObservableProperty]
    public virtual partial string AddressText { get; set; }

    /// <summary>
    /// Есть ли страница в истории назад. Управляется видом (WebView2).
    /// </summary>
    [Browsable(false)]
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GoBackCommand))]
    public virtual partial bool CanGoBack { get; set; }

    /// <summary>
    /// Есть ли страница в истории вперёд. Управляется видом (WebView2).
    /// </summary>
    [Browsable(false)]
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GoForwardCommand))]
    public virtual partial bool CanGoForward { get; set; }

    /// <summary>Идёт загрузка страницы. Управляется видом (WebView2).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StopCommand))]
    [Browsable(false)]
    public virtual partial bool IsLoading { get; set; }

    /// <summary>
    /// Начальная навигация вкладки: восстановленный Url или StartUrl.
    /// Вызывается мостом после инициализации WebView2. Повторно
    /// пересозданный вид не перезагружает страницу, если контрол уже на ней.
    /// </summary>
    public void BeginNavigation()
    {
        string target = string.IsNullOrWhiteSpace(CurrentUrl) ? StartUrl : CurrentUrl;

        if (string.Equals(Navigator.CurrentUrl, target, StringComparison.Ordinal))
            return;

        AddressText = target;
        NavigateTo(target);
    }

    // --- Вызывается видом при событиях WebView2 ---

    /// <summary>
    /// Вид проставляет статус загрузки и готовность истории навигации.
    /// </summary>
    internal void OnNavigationStateChanged(bool isLoading, bool canGoBack, bool canGoForward)
    {
        IsLoading = isLoading;
        CanGoBack = canGoBack;
        CanGoForward = canGoForward;
    }

    /// <summary>
    /// Адрес сменился (в т.ч. SPA-переходы без перезагрузки страницы).
    /// </summary>
    internal void OnSourceChanged(string? url)
    {
        if (string.IsNullOrEmpty(url))
            return;

        CurrentUrl = url;
        AddressText = url;
        ToolTip = url;
    }

    internal void RaiseOpenInNewTab(string url) => OpenInNewTabRequested?.Invoke(this, url);

    /// <summary>
    /// Отображать ли панель навигации в верхней части вкладки. Управляет
    /// видимостью слота целиком: скрывается и стандартная панель BrowserView,
    /// и кастомная панель, подставленная приложением в слот NavigationPanel.
    /// </summary>
    [Browsable(true)]
    [ObservableProperty]
    public virtual partial bool IsNavigationPanelVisible { get; set; } = true;

    #region Команды панели инструментов

    [RelayCommand]
    private void Go() => NavigateTo(AddressText);

    [RelayCommand]
    private void GoHome() => NavigateTo(StartUrl);

    [RelayCommand(CanExecute = nameof(CanGoBackInternal))]
    private void GoBack() => Navigator.GoBack();
    private bool CanGoBackInternal() => CanGoBack;

    [RelayCommand(CanExecute = nameof(CanGoForwardInternal))]
    private void GoForward() => Navigator.GoForward();
    private bool CanGoForwardInternal() => CanGoForward;

    [RelayCommand]
    private void Reload() => Navigator.Reload();

    [RelayCommand(CanExecute = nameof(IsLoadingInternal))]
    private void Stop() => Navigator.Stop();
    private bool IsLoadingInternal() => IsLoading;

    [RelayCommand]
    private void OpenExternal()
    {
        if (string.IsNullOrWhiteSpace(CurrentUrl))
            return;

        try
        {
            // shell-execute: откроется системный браузер по умолчанию.
            // VM сознательно без сервисов (она — базовый тип Shell), поэтому
            // редкий сбой запуска внешнего браузера не логируется и не критичен.
            Process.Start(
                new ProcessStartInfo(CurrentUrl) 
                { 
                    UseShellExecute = true 
                });
        }
        catch (Exception)
        {
            // Нет системного обработчика URL — просто ничего не делаем.
        }
    }

    /// <summary>
    /// Навигация с поправкой ввода: без схемы — добавить https://.
    /// </summary>
    private void NavigateTo(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return;

        string trimmed = url.Trim();

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out Uri? uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            trimmed = $"{Uri.UriSchemeHttps}://{trimmed}";
        }

        Navigator.Navigate(trimmed);
    }

    #endregion

    #region Реализация IPersistableDocument

    public void SaveState(WorkspaceDocument state)
    {
        // URL вкладки хранится в поле Content (FilePath занят файловыми документами).
        state.Content = string.IsNullOrWhiteSpace(CurrentUrl) ? StartUrl : CurrentUrl;
    }

    public void LoadState(WorkspaceDocument state)
    {
        ContentId = state.ContentId;
        Title = string.IsNullOrWhiteSpace(state.Title) ? "Новая вкладка" : state.Title;
        CurrentUrl = string.IsNullOrWhiteSpace(state.Content) ? StartUrl : state.Content;
        AddressText = CurrentUrl;
        ToolTip = CurrentUrl;
    }

    #endregion
}
