namespace AvalonPad.Core.AvalonDock.Services;

/// <summary>
/// Атомарная запись файла в пределах одной файловой системы: сначала tmp-файл,
/// затем File.Move с overwrite. Единая реализация для WorkspaceService (workspace.json)
/// и LayoutSerializerService (layout.xml) — раньше логика дублировалась и расходилась
/// (в одном месте был retry, в другом нет).
///
/// При любой ошибке записи/переноса tmp-файл удаляется (не остаётся «осиротевший»
/// path.tmp). Ошибки записи (см. WriteFailures) — возвращаются через error;
/// прочие (например XmlException от делегата) — пробрасываются вызывающему.
/// Retry при IOException: файл может быть кратковременно занят антивирусом/индексатором;
/// пауза 50 мс допустима — Save вызывается при закрытии окна, не в интерактиве.
/// </summary>
public static class AtomicFile
{
    private const int RetryDelayMs = 50;

    private static readonly Type[] WriteFailures =
    [
        typeof(IOException),
        typeof(UnauthorizedAccessException),
        typeof(NotSupportedException),
        typeof(System.Security.SecurityException)
    ];

    /// <summary>
    /// Пишет <paramref name="write"/> в path.tmp, затем атомарно заменяет path.
    /// Возвращает false при ошибке записи (детали — в <paramref name="error"/>);
    /// путь/делегат null или пустые — false с error = null, действий нет.
    /// </summary>
    public static bool TryWrite(string path, Action<Stream> write, out Exception? error)
    {
        error = null;

        if (string.IsNullOrEmpty(path) || write is null)
            return false;

        var tmpPath = path + ".tmp";

        try
        {
            using (var stream = File.Create(tmpPath))
                write(stream);

            MoveWithRetry(tmpPath, path);
            return true;
        }
        catch (Exception ex)
        {
            TryDelete(tmpPath);

            if (!WriteFailures.Contains(ex.GetType()))
                throw;

            error = ex;
            return false;
        }
    }

    private static void MoveWithRetry(string tmpPath, string path)
    {
        try
        {
            File.Move(tmpPath, path, overwrite: true);
        }
        catch (IOException)
        {
            Thread.Sleep(RetryDelayMs);
            File.Move(tmpPath, path, overwrite: true);
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch
        {
            // best effort: не удалось убрать tmp — не маскируем исходную ошибку
        }
    }
}
