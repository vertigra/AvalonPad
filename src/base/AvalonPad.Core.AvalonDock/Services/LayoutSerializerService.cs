using AvalonDock.Core;
using AvalonDock.Layout;
using AvalonDock.Serializer.Xml;
using AvalonPad.Core.AvalonDock.IO;
using Microsoft.Extensions.Logging;
using System.Xml;

namespace AvalonPad.Core.AvalonDock.Services;

/// <summary>
/// Сериализация layout AvalonDock в XML.
/// Сохраняет: положение панелей, ширины/высоты, floating-окна,
/// состояние IsAutoHidden, порядок вкладок, активную вкладку.
///
/// Использует XmlLayoutSerializer из пакета Dirkster.AvalonDock.Serializer.Xml.
/// В v5 API изменился по сравнению с v4:
///   - Конструктор принимает IDockingManager (не DockingManager)
///   - Serialize/Deserialize принимают Stream/TextWriter/string (не XmlTextWriter)
///   - LayoutSerializationCallback — это событие (+=), не свойство (=)
///   - Для отмены элемента: args.UnresolvedContentHandling = UnresolvedContentHandling.Remove
///     (вместо args.Cancel = true в v4)
/// </summary>
public interface ILayoutSerializerService
{
    /// <summary>Сохранить layout в файл.</summary>
    void Serialize(IDockingManager manager, string path);

    /// <summary>Восстановить layout из файла. Возвращает false, если файл не существует или повреждён.</summary>
    bool Deserialize(IDockingManager manager, string path);
}

public sealed class LayoutSerializerService : ILayoutSerializerService
{
    private readonly ILogger<LayoutSerializerService> mLogger;
    public LayoutSerializerService(ILogger<LayoutSerializerService> logger)
    {
        mLogger = logger;
    }

    public void Serialize(IDockingManager manager, string path)
    {
        if (manager is null || string.IsNullOrEmpty(path))
        {
            mLogger.LogWarning("[Layout] Serialize пропущен: manager или path не заданы");
            return;
        }

        // Атомарная запись: tmp удаляется при ошибке, ошибка — false + error,
        // XmlException делегата сюда тоже приходит (исключения не пробрасываются);
        // best-effort — не роняем OnWindowClosed, при следующем запуске layout
        // восстановится из старого файла
        if (!AtomicFileWriter.TryWrite(path, new XmlLayoutSerializer(manager).Serialize, out var error))
            mLogger.LogError(error, "[Layout] Не удалось сохранить layout ({Path})", path);
    }

    public bool Deserialize(IDockingManager manager, string path)
    {
        if (manager is null || string.IsNullOrEmpty(path))
            return false;

        if (!File.Exists(path))
        {
            mLogger.LogDebug("[Layout] Файл layout не найден ({Path})", path);
            return false;
        }

        try
        {
            var serializer = new XmlLayoutSerializer(manager);

            // В v5 это событие — подписка через +=, не присваивание.
            // Колбэк вызывается для каждого элемента layout при десериализации.
            // args.Content — объект VM, найденный в DocumentsSource/AnchorablesSource
            //                по ContentId. Если null — VM не найдена.
            // args.UnresolvedContentHandling:
            //   - Remove (по умолчанию) — элемент удаляется из layout
            //   - Hide — элемент остаётся скрытым
            EventHandler<LayoutSerializationCallbackEventArgs> callback = (_, args) =>
            {
                if (args.Content is null)
                {
                    var contentId = (args.Model as LayoutContent)?.ContentId ?? "(unknown)";
                    mLogger.LogWarning("[Layout] Неразрешённый элемент layout ({ContentId}) — удалён", contentId);
                    args.UnresolvedContentHandling = UnresolvedContentHandling.Remove;
                }
            };

            serializer.LayoutSerializationCallback += callback;

            try
            {
                serializer.Deserialize(path);
            }
            finally
            {
                serializer.LayoutSerializationCallback -= callback;
            }

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or XmlException or InvalidOperationException)
        {
            mLogger.LogError(ex, "[Layout] Не удалось восстановить layout ({Path})", path);
            return false;
        }
    }
}
