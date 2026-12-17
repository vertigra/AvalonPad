using AvalonPad.Core.AvalonDock.ViewModels;

namespace AvalonPad.Core.Services;

/// <summary>
/// Каталог документов — единая точка создания документов приложения.
/// Знание о конкретных типах документов живёт в приложении (реализация каталога),
/// оболочка (Shell) работает только с контрактом.
/// </summary>
public interface IDocumentsFactory
{
    /// <summary>
    /// Создать документ по имени типа. null — тип каталогу неизвестен.
    /// Используется при восстановлении вкладок из workspace.json.
    /// </summary>
    AvalonDocumentViewModel? Create(string documentTypeName);

    /// <summary>
    /// Создать документ заданного типа через DI — единый путь создания
    /// документов и для кода приложения (пункты меню, специализированные
    /// фабрики), и для восстановления workspace. Тип должен быть
    /// зарегистрирован в DI приложения (transient).
    /// </summary>
    TDocument Create<TDocument>() where TDocument : AvalonDocumentViewModel;
}
