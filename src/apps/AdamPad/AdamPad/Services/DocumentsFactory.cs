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
    private readonly Dictionary<string, Func<AvalonDocumentViewModel?>> mFactories = new(StringComparer.Ordinal);
    private readonly IServiceProvider mServices;

    public DocumentsFactory(IServiceProvider services)
    {
        mServices = services;

        Register(typeof(EditorTabViewModel).FullName!, () => mServices.GetRequiredService<EditorTabViewModel>());
        Register(typeof(BaseSettingsViewModel).FullName!, () => mServices.GetRequiredService<BaseSettingsViewModel>());

        // Вкладка браузера AdamPad — наследник базового (п. 6.7): новые вкладки
        // создаются этим типом, в workspace.json сохраняется его FullName
        Register(typeof(BrowserViewModel).FullName!, () => mServices.GetRequiredService<BrowserViewModel>());

        // В workspace.json старых версий сохранено имя базового типа. Базовый
        // тип абстрактный (п. 6.12) и напрямую не создаётся: вкладка
        // восстанавливается полноценным наследником — рендер (свой вид со
        // слотом) и политика target="_blank" работают как у новых вкладок
        Register(typeof(BaseBrowserViewModel).FullName!, () => mServices.GetRequiredService<BrowserViewModel>());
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
    /// Абстрактные базовые типы (Base*) не создаются: документ — всегда
    /// конкретный наследник приложения.
    /// </summary>
    public TDocument Create<TDocument>() where TDocument : AvalonDocumentViewModel
    {
        if (typeof(TDocument).IsAbstract)
        {
            throw new InvalidOperationException(
                $"{typeof(TDocument).Name} — абстрактный базовый документ и напрямую не создаётся: " +
                $"определите и создайте наследника приложения (например, Create<{nameof(BrowserViewModel)}>())");
        }

        return mServices.GetRequiredService<TDocument>();
    }
}
