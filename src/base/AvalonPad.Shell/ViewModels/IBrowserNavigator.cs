namespace AvalonPad.Shell.ViewModels;

/// <summary>
/// Мост между BrowserDocumentViewModel и веб-контролом вида (WebView2).
/// VM остаётся без зависимостей на конкретный контрол: мост — transient-
/// сервис WebView2Navigator (п. 6.8 в docs/architecture.md), контейнер
/// выдаёт его вместе с VM, вид привязывает мост к своему контролу.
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
