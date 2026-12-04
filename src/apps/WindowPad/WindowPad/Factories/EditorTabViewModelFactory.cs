using WindowPad.ViewModels;
using AvalonPad.Core.Services;
using System;

namespace WindowPad.Factories;

/// <summary>
/// Специализированная фабрика EditorTabViewModel — настраивает экземпляр
/// (заголовок, содержимое, загрузка файла). Само создание документов идёт
/// через DocumentCatalog (фабрика DI) — единый путь с восстановлением
/// workspace: внутри это тот же Create&lt;EditorTabViewModel&gt;().
///
/// Регистрация в DI:
///   services.AddSingleton&lt;IEditorTabViewModelFactory, EditorTabViewModelFactory&gt;();
///   services.AddTransient&lt;EditorTabViewModel&gt;();
/// </summary>
public interface IEditorTabViewModelFactory
{
    /// <summary>
    /// Создать новый документ с заданным заголовком и содержимым. Увеличивает счетчик открытых докуметов 
    /// </summary>
    EditorTabViewModel CreateNew(string title, string content);

    /// <summary>Создать документ и загрузить в него содержимое файла.</summary>
    EditorTabViewModel CreateFromFile(string filePath);

}

public sealed class EditorTabViewModelFactory : IEditorTabViewModelFactory
{
    private readonly IDocumentsFactory mDocumentCatalog;

    public EditorTabViewModelFactory(IDocumentsFactory documentCatalog)
    {
        mDocumentCatalog = documentCatalog;
    }

    public EditorTabViewModel CreateNew(string title, string content)
    {
        var doc = mDocumentCatalog.Create<EditorTabViewModel>();
        doc.Title = title;
        doc.Content = content;
        doc.IsModified = false;

        return doc;
    }

    public EditorTabViewModel CreateFromFile(string filePath)
    {
        EditorTabViewModel doc = mDocumentCatalog.Create<EditorTabViewModel>();
        doc.LoadFile(filePath);

        return doc;
    }
}
