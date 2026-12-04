using AvalonPad.Core.AvalonDock.ViewModels;
using AvalonPad.Core.Services;
using AvalonPad.Shell.ViewModels;
using AdamPad.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.Generic;

namespace AdamPad.Services;

/// <summary>
/// Каталог документов приложения: по имени типа из workspace.json создаёт экземпляр.
/// Знание о конкретных документах живёт здесь, а не в PersistenceService (Shell).
/// Новые типы документов регистрируются методом Register.
/// </summary>
public sealed class DocumentsFactory : IDocumentsFactory
{
    private readonly Dictionary<string, Func<AvalonDocumentViewModel?>> mFactories = [with(StringComparer.Ordinal)];
    private readonly IServiceProvider mServices;

    public DocumentsFactory(IServiceProvider services)
    {
        mServices = services;

        Register(typeof(EditorTabViewModel).FullName!, () => mServices.GetRequiredService<EditorTabViewModel>());
        Register(typeof(SettingsViewModel).FullName!, () => mServices.GetRequiredService<SettingsViewModel>());

        // Вкладка браузера AdamPad — наследник базового (п. 6.7): новые вкладки
        // создаются этим типом, в workspace.json сохраняется его FullName
        Register(typeof(AdamPadBrowserDocumentViewModel).FullName!, () => mServices.GetRequiredService<AdamPadBrowserDocumentViewModel>());

        // Базовый тип оставлен для workspace.json старых версий: сохранённые
        // вкладки браузера восстанавливаются как BrowserViewModel
        // (рендер — базовый BrowserView из DataTemplate базового типа)
        Register(typeof(BaseBrowserViewModel).FullName!, () => mServices.GetRequiredService<BaseBrowserViewModel>());
    }

    /// <summary>
    /// Зарегистрировать фабрику документа по полному имени типа.
    /// </summary>
    public void Register(string documentTypeName, Func<AvalonDocumentViewModel?> factory) => mFactories[documentTypeName] = factory;

    /// <summary>
    /// Создать документ по имени типа из workspace.json. null — тип неизвестен.
    /// </summary>
    public AvalonDocumentViewModel? Create(string documentTypeName) => mFactories.TryGetValue(documentTypeName, out var factory) ? factory() : null;

    /// <summary>
    /// Создать документ заданного типа через DI — единый путь создания документов:
    /// им же пользуются пункты меню и специализированные фабрики приложений.
    /// </summary>
    public TDocument Create<TDocument>() where TDocument : AvalonDocumentViewModel => mServices.GetRequiredService<TDocument>();
}
