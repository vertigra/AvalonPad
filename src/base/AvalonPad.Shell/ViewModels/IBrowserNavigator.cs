namespace AvalonPad.Shell.ViewModels;

/// <summary>
/// Мост между BrowserDocumentViewModel и веб-контролом вида (WebView2).
/// VM остаётся без зависимостей на конкретный контрол: вид адаптирует
/// WebView2 к этому контракту и подставляет себя в Navigator.
/// </summary>
public interface IBrowserNavigator
{
    /// <summary>Текущий адрес контрола (или null, если ещё не выполнялась навигация).</summary>
    string? CurrentUrl { get; }

    /// <summary>Перейти по адресу.</summary>
    void Navigate(string url);

    void GoBack();
    void GoForward();
    void Reload();
    void Stop();
}
