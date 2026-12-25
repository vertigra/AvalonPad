using AvalonDock.Core.Events;
using AvalonPad.Core.AvalonDock.EventArguments;
using AvalonPad.Core.AvalonDock.ViewModels;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;
using System.Collections.ObjectModel;
using System.ComponentModel;

namespace AvalonPad.Core.AvalonDock.Services;

public interface IDockWindowService : INotifyPropertyChanged, IDisposable
{
    public ReadOnlyObservableCollection<AvalonDocumentViewModel> Documents { get; }
    AvalonDocumentViewModel? ActiveDocument { get;  }
    void OpenDocument(AvalonDocumentViewModel doc);
    void ActivateDocument(AvalonDocumentViewModel doc);
    bool CloseDocument(AvalonDocumentViewModel doc);
}

public sealed partial class DockWindowService : ObservableObject, IDockWindowService
{
    private readonly ILogger<DockWindowService> mLogger;
    private readonly IDockEventBinder mDockEventBinder;

    private readonly ObservableCollection<AvalonDocumentViewModel> mDocuments = [];

    public DockWindowService(IDockEventBinder dockEventBinder, ILogger<DockWindowService> logger)
    {
        mLogger = logger;
        mDockEventBinder = dockEventBinder;

        Documents = new ReadOnlyObservableCollection<AvalonDocumentViewModel>(mDocuments);

        dockEventBinder.ActiveContentChanged += OnActiveContentChanged;
        dockEventBinder.DocumentClosing += OnDocumentClosing;
    }

    public ReadOnlyObservableCollection<AvalonDocumentViewModel> Documents { get; }

    [ObservableProperty]
    public partial AvalonDocumentViewModel? ActiveDocument { get; private set; }

    partial void OnActiveDocumentChanged(AvalonDocumentViewModel? value)
    {
        mLogger.LogTrace($"Активный документ {value?.Title ?? "Title не определен"}");
    }

    public void OpenDocument(AvalonDocumentViewModel doc)
    {
        ArgumentNullException.ThrowIfNull(doc);

        if (Documents.Contains(doc))
        {
            ActivateDocument(doc);
            return;
        }

        mDocuments.Add(doc);
    }

    public void ActivateDocument(AvalonDocumentViewModel doc)
    {
        ArgumentNullException.ThrowIfNull(doc);

        if (!Documents.Contains(doc))
        {
            mLogger.LogDebug("ActivateDocument: документ не найден в коллекции {Title}", doc.Title);
            return;
        }

        ActiveDocument = doc;
        doc.IsActive = true;
    }

    public bool CloseDocument(AvalonDocumentViewModel doc)
    {
        if (doc is null)
            return false;

        if (!Documents.Contains(doc))
            return false;

        if (!doc.ConfirmClose())
            return false;

        mDocuments.Remove(doc);

        // AvalonDock сам активирует первую оставшуюся вкладку после Remove
        // (LayoutDocumentPane пересчитывает SelectedContent). ActiveDocument
        // синхронизируется через ActiveContentChanged → ActivateDocument.
        // Установка ActiveDocument здесь — no-op, перезаписывается.
        return true;
    }

    private void OnActiveContentChanged(object? sender, ActiveContentChangedEventArgs e)
    {
        if (e.NewContent is AvalonDocumentViewModel doc)
        {
            ActivateDocument(doc);
            return;
        }

        // Активный контент — не документ (панель) или null (документов нет):
        // ActiveDocument должен быть null, иначе панель свойств и команды
        // работают с документом, который не активен в UI.
        if (ActiveDocument is not null)
            ActiveDocument = null;
    }

    private void OnDocumentClosing(object? sender, DocumentCancelEventArgs e)
    {
        if (e.Document.Content is not AvalonDocumentViewModel doc) 
            return;

        if (!doc.ConfirmClose())
        {
            e.Cancel = true; // Отменяем закрытие в AvalonDock
            return;
        }

        // Если согласился - AvalonDock сам закроет, но нужно удалить из коллекции
        mDocuments.Remove(doc);
    }

    public void Dispose()
    {
        mDockEventBinder.ActiveContentChanged -= OnActiveContentChanged;
        mDockEventBinder.DocumentClosing -= OnDocumentClosing;
    }
}
