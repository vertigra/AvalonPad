using AvalonPad.Core.AvalonDock.Model;
using Microsoft.Extensions.Logging;
using System.Text.Json;

namespace AvalonPad.Core.AvalonDock.Services;

public interface IWorkspaceService
{
    WorkspaceState Load(string path);

    /// <summary>
    /// Сохраняет workspace атомарно (tmp + File.Move).
    /// Побочный эффект: обновляет <see cref="WorkspaceState.SavedAt"/> (UTC).
    /// </summary>
    void Save(string path, WorkspaceState state);
}

public sealed class WorkspaceService : IWorkspaceService
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly ILogger<WorkspaceService> mLogger;

    public WorkspaceService(ILogger<WorkspaceService> logger)
    {
        mLogger = logger;
    }

    public WorkspaceState Load(string path)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
            return new WorkspaceState();

        try
        {
            var json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<WorkspaceState>(json, Options) ?? new WorkspaceState();
        }
        catch (JsonException ex)
        {
            // Битый/устаревший JSON — не ошибка приложения: восстановить workspace
            // не удалось, приложение продолжает с пустым состоянием
            mLogger.LogWarning(ex, "[Workspace] JSON не разобран ({Path})", path);
            return new WorkspaceState();
        }
        catch (IOException ex)
        {
            mLogger.LogError(ex, "[Workspace] Ошибка чтения ({Path})", path);
            return new WorkspaceState();
        }
        catch (UnauthorizedAccessException ex)
        {
            mLogger.LogError(ex, "[Workspace] Нет доступа ({Path})", path);
            return new WorkspaceState();
        }
    }

    public void Save(string path, WorkspaceState state)
    {
        if (state is null || string.IsNullOrEmpty(path))
            return;

        state.SavedAt = DateTime.UtcNow;

        try
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                Directory.CreateDirectory(directory);

            // Атомарная запись (tmp + Move) — общий helper с LayoutSerializerService;
            // при сбое tmp удаляется, ошибка логируется, приложение не падает
            if (!AtomicFile.TryWrite(path, stream => JsonSerializer.Serialize(stream, state, Options), out var error))
                mLogger.LogError(error, "[Workspace] Не удалось сохранить workspace ({Path})", path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            mLogger.LogError(ex, "[Workspace] Не удалось сохранить workspace ({Path})", path);
        }
    }
}
