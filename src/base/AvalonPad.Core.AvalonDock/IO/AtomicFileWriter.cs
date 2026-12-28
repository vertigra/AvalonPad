namespace AvalonPad.Core.AvalonDock.IO;

/// <summary>
/// Атомарная запись файла: tmp-файл + File.Move (overwrite) — читатель никогда
/// не видит частично записанный файл. Используется WorkspaceService (workspace.json)
/// и LayoutSerializerService (layout.xml).
///
/// Один контракт: false + error при любой ошибке (включая исключение делегата),
/// tmp-файл удаляется; исключения не пробрасываются — сохранение best-effort.
/// Retry при IOException на Move: tmp может быть кратко занят антивирусом/индексатором;
/// запись идёт при закрытии окна, пауза 50 мс допустима.
/// </summary>
public static class AtomicFileWriter
{
    private const int RetryDelayMs = 50;

    public static bool TryWrite(string path, Action<Stream> write, out Exception? error)
    {
        error = null;

        if (string.IsNullOrEmpty(path) || write is null)
            return false;

        var tmpPath = path + ".tmp";

        try
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                Directory.CreateDirectory(directory);

            using (var stream = File.Create(tmpPath))
                write(stream);

            try
            {
                File.Move(tmpPath, path, overwrite: true);
            }
            catch (IOException)
            {
                Thread.Sleep(RetryDelayMs);
                File.Move(tmpPath, path, overwrite: true);
            }

            return true;
        }
        catch (Exception ex)
        {
            try { File.Delete(tmpPath); } catch { /* не маскируем исходную ошибку */ }
            error = ex;
            return false;
        }
    }
}
