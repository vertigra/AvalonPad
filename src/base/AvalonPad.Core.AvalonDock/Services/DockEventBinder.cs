using AvalonDock.Core;
using AvalonDock.Core.Events;
using AvalonDock.Layout;
using AvalonPad.Core.AvalonDock.EventArguments;

namespace AvalonPad.Core.AvalonDock.Services;

public interface IDockEventBinder : IDisposable
{
    event EventHandler<ActiveContentChangedEventArgs>? ActiveContentChanged;
    event EventHandler<DocumentCancelEventArgs>? DocumentClosing;
    event EventHandler<DocumentEventArgs>? DocumentClosed;
    event EventHandler<AnchorableEventArgs>? AnchorableHidden;
    event EventHandler<AnchorableEventArgs>? AnchorableClosed;
    event EventHandler? LayoutChanged;
}

/// <summary>
/// Реле-сервис: переводит события AvalonDock (<see cref="IDockingManager"/>) в обычные
/// .NET-события. Подписывается на менеджер через <see cref="IDockingManagerService.ManagerChanged"/>
/// (менеджер появляется в WindowLifecycleService.OnLoaded) и на <see cref="LayoutRoot.Updated"/>
/// (структурные изменения — перемещение, показ/скрытие, dock/undock, смена ширины;
/// manager.LayoutChanged срабатывает только при полной замене layout).
/// Двухфазная подписка: manager.LayoutChanged → переподписка на Layout.Updated.
/// </summary>
public sealed class DockEventBinder : IDockEventBinder
{
    public event EventHandler<ActiveContentChangedEventArgs>? ActiveContentChanged;
    public event EventHandler<DocumentCancelEventArgs>? DocumentClosing;
    public event EventHandler<DocumentEventArgs>? DocumentClosed;
    public event EventHandler<AnchorableEventArgs>? AnchorableHidden;
    public event EventHandler<AnchorableEventArgs>? AnchorableClosed;
    public event EventHandler? LayoutChanged;

    private readonly IDockingManagerService mProvider;
    private IDockingManager? mDockingManager;
    private LayoutRoot? mLayoutRoot;

    public DockEventBinder(IDockingManagerService provider)
    {
        ArgumentNullException.ThrowIfNull(provider);

        mProvider = provider;
        mProvider.ManagerChanged += OnManagerChanged;

        // Manager мог быть установлен до создания биндера (порядок резолва DI):
        // ManagerChanged тогда уже не выстрелит — подписываемся сразу.
        if (mProvider.Manager is not null)
            TrySubscribe(mProvider.Manager);
    }

    private void OnManagerChanged(object? sender, EventArgs e)
    {
        if (ReferenceEquals(mDockingManager, mProvider.Manager))
            return;

        Unsubscribe();
        TrySubscribe(mProvider.Manager);
    }

    private void TrySubscribe(IDockingManager? manager)
    {
        if (manager is null)
            return;

        if (ReferenceEquals(mDockingManager, manager))
            return;

        // Defensive: если уже подписаны на другой manager — отписываемся
        if (mDockingManager is not null)
            Unsubscribe();

        mDockingManager = manager;

        manager.ActiveContentChanged += OnActiveContentChanged;
        manager.DocumentClosing += OnDocumentClosing;
        manager.DocumentClosed += OnDocumentClosed;
        manager.AnchorableHidden += OnAnchorableHidden;
        manager.AnchorableClosed += OnAnchorableClosed;
        manager.LayoutChanged += OnLayoutManagerChanged;

        // Если Layout уже есть — подписываемся сразу
        TrySubscribeLayout((LayoutRoot?)manager.Layout);
    }

    private void OnLayoutManagerChanged(object? sender, EventArgs e)
    {
        // Layout только что установился (или заменился) — подписываемся заново
        TryUnsubscribeLayout();
        TrySubscribeLayout((LayoutRoot?)mDockingManager?.Layout);
    }

    private void TrySubscribeLayout(LayoutRoot? root)
    {
        if (root is null)
            return;

        if (ReferenceEquals(mLayoutRoot, root))
            return;

        if (mLayoutRoot is not null)
            TryUnsubscribeLayout();

        mLayoutRoot = root;
        // Updated срабатывает при ЛЮБЫХ структурных изменениях во всём дереве:
        // перемещение, показ, скрытие, dock/undock, смена ширины
        root.Updated += OnLayoutUpdated;
    }

    private void TryUnsubscribeLayout()
    {
        if (mLayoutRoot is null)
            return;

        mLayoutRoot.Updated -= OnLayoutUpdated;
        mLayoutRoot = null;
    }

    private void Unsubscribe()
    {
        if (mDockingManager is null)
            return;

        mDockingManager.ActiveContentChanged -= OnActiveContentChanged;
        mDockingManager.DocumentClosing -= OnDocumentClosing;
        mDockingManager.DocumentClosed -= OnDocumentClosed;
        mDockingManager.AnchorableHidden -= OnAnchorableHidden;
        mDockingManager.AnchorableClosed -= OnAnchorableClosed;
        mDockingManager.LayoutChanged -= OnLayoutManagerChanged;

        TryUnsubscribeLayout();
        mDockingManager = null;
    }

    public void Dispose()
    {
        mProvider.ManagerChanged -= OnManagerChanged;
        Unsubscribe();
    }

    private void OnActiveContentChanged(object? sender, EventArgs e)
    {
        var newContent = (sender as IDockingManager ?? mDockingManager)?.ActiveContent;
        ActiveContentChanged?.Invoke(sender, new ActiveContentChangedEventArgs { NewContent = newContent });
    }

    /// <summary>
    /// e пробрасывается напрямую: подписчик может выставить e.Cancel = true.
    /// Если подписчиков станет несколько — второй должен уважать уже выставленный Cancel.
    /// </summary>
    private void OnDocumentClosing(object? sender, DocumentCancelEventArgs e) => DocumentClosing?.Invoke(sender, e);

    private void OnDocumentClosed(object? sender, DocumentEventArgs e) => DocumentClosed?.Invoke(sender, e);

    private void OnAnchorableHidden(object? sender, AnchorableEventArgs e) => AnchorableHidden?.Invoke(sender, e);

    private void OnAnchorableClosed(object? sender, AnchorableEventArgs e) => AnchorableClosed?.Invoke(sender, e);

    private void OnLayoutUpdated(object? sender, EventArgs e) => LayoutChanged?.Invoke(mDockingManager, e);
}
