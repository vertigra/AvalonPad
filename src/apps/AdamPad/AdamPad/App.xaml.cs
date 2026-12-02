using AvalonPad.Core.AvalonDock.Services;
using AvalonPad.Core.Models;
using AvalonPad.Core.Services;
using AvalonPad.Core.Services.AvalonDock;
using AdamPad.Core.Models;
using AdamPad.Factories;
using AdamPad.Services;
using AdamPad.ViewModels;
using AvalonPad.Shell.Extensions;
using AvalonPad.Shell.Services;
using AvalonPad.Shell.ViewModels;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;
using Serilog.Events;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Windows;

namespace AdamPad;

public partial class App : Application
{
    private readonly IHost mHost;
    private readonly ObservableCollection<string> mUiLogLines = [];
    private readonly Exception? mLoadException = null;
    private readonly Dictionary<string, string> mErrorConfigProperties = [];

    public App()
    {
        AppPathService appPathService = new();
        
        AdamPadSettings settings = new();
        SettingsService settingsService = new(settings, appPathService);

        try
        {
            mErrorConfigProperties = settingsService.Load();
        }
        catch(Exception ex)
        {
            mLoadException = ex;
        }

        var currentSettings = settingsService.Current;

        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Verbose()
            .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
            .MinimumLevel.Override("System", LogEventLevel.Warning)
            .Enrich.FromLogContext()
            .WriteTo.Async(a => a.File(
                settings.LogFilePath,
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: settings.RetainedFileCountLimit,
                levelSwitch: settingsService.GlobalLevelSwitch,
                outputTemplate: settings.FileLogTemplate))
            .WriteTo.ObservableSink(mUiLogLines, levelSwitch: settingsService.OutputPanelSwitch)
            .CreateLogger();

        if (settingsService.IsFirstRun)
        {
            Log.Information("Первый запуск: файл настроек не найден, создан со значениями по умолчанию");
        }

        if (mLoadException != null)
        {
            Log.Error(mLoadException, "Ошибка при загрузке настроек, используются настройки по умолчанию");
        }

        if (mErrorConfigProperties.Count > 0)
        {
            foreach (KeyValuePair<string, string> property in mErrorConfigProperties)
            {
                Log.Warning("Настройка {propertyName} не прочитана: {propertyError}", property.Key, property.Value);
            }
        }

        mHost = Host.CreateDefaultBuilder()
            .ConfigureServices((_, services) =>
            {
                services.AddSingleton<IAppPathService>(appPathService);
                services.AddSingleton<AdamPadSettings>(settings);
                services.AddSingleton<ISettingsService>(settingsService);

                // Serilog.ILogger — глобальный логер
                services.AddSingleton(Log.Logger);
                services.AddLogging(loggingBuilder => loggingBuilder.AddSerilog(dispose: true));

                // Базовый логер (без контекста) — для тех, кому не нужен SourceContext
                services.AddSingleton<ILogService>(sp => new LogService(sp.GetRequiredService<ILogger>(), mUiLogLines));
   
                // Типизированный логер — добавляет SourceContext автоматически
                services.AddSingleton(typeof(ILogService<>), typeof(LogService<>));

                services.AddSingleton<IPersistenceService, PersistenceService>();
                
                // --- Сервисы приложения ---

                services.AddSingleton<IDialogService, DialogService>();
                services.AddSingleton<IFileService, FileService>();
                services.AddSingleton<IWorkspaceService, WorkspaceService>();

                // Слабосвязанные сообщения
                services.AddSingleton<IMessenger, WeakReferenceMessenger>();
                
                // Holder для DockingManager
                services.AddSingleton<IDockingManagerProvider, DockingManagerProvider>();

                // Подписка на события DockingManager 
                services.AddSingleton<IDockEventBinder, DockEventBinder>();

                // Жизненный цикл окна (Loaded/Closed) 
                services.AddSingleton<IWindowLifecycleService, WindowLifecycleService>();

                // Сериализация layout (положение панелей, ширины, floating-окна)
                services.AddSingleton<ILayoutSerializerService, LayoutSerializerService>();

                // фабрика тем, с типами AvalonDock
                services.AddSingleton<IThemeFactoryService, ThemeFactoryService>();
                // Управление темами оформления
                services.AddSingleton<IThemeService, ThemeService>();

                // Сервис управления панелями (Toolbox)
                services.AddSingleton<IToolboxService, ToolboxService>();

                // Специализированная фабрика редактора: создаёт документы через
                // DocumentCatalog (единый путь с восстановлением workspace),
                // сама только настраивает экземпляр
                services.AddSingleton<IEditorTabViewModelFactory, EditorTabViewModelFactory>();

                // Каталог документов: какие типы восстанавливать из workspace.json
                // (PersistenceService конкретных типов не знает)
                services.AddSingleton<IDocumentCatalog, DocumentCatalog>();

                // Сервис по управлению документами
                services.AddSingleton<IDockWindowService, DockWindowService>();

                // --- Документы: каждый раз новый экземпляр (transient) ---
                // Мост WebView2 ↔ VM вкладки браузера — тоже transient: контейнер
                // выдаёт его вместе с VM (п. 6.8), вид привязывает мост к контролу
                services.AddTransient<WebView2Navigator>();
                services.AddTransient<EditorTabViewModel>();
                // Вкладка браузера AdamPad — наследник базового (п. 6.7): новые
                // вкладки создаются этим типом; политика target="_blank" — в самом
                // наследнике. Базовый тип оставлен для workspace.json старых версий
                services.AddTransient<AdamPadBrowserDocumentViewModel>();
                services.AddTransient<BrowserDocumentViewModel>();

                services.AddSingleton<SettingsViewModel>();

                // --- Панели (один экземпляр на всё приложение) ---
                // «Свойства» — свой наследник базовой панели Shell (строки
                // отражения базы + строка «Приложение»); рядом — VM футера-сводки
                // (символы/слова/строки), которую наследник подставляет в слот
                // ExtensionContent базовой панели. Базовую панель не регистрируем
                services.AddSingleton<AdamPad.ViewModels.DocumentStatsViewModel>();
                services.AddSingleton<AdamPad.ViewModels.AdamPadPropertiesToolboxViewModel>();
                services.AddSingleton<OutputToolboxViewModel>();

                // --- Главная ViewModel и главное окно — свои у приложения ---
                services.AddSingleton<AdamPad.ViewModels.MainViewModel>();
                services.AddSingleton<AdamPad.Views.MainView>();
            })
            .UseSerilog()
            .Build();
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        await mHost.StartAsync();

        // Eager-resolve синглтон SettingsViewModel — конструктор регистрирует
        // обработчик OpenSettingsMessage в WeakReferenceMessenger. Без этого
        // команда "Настройки → Параметры" будет молча терять сообщение,
        // если в workspace.json не было сохранённой вкладки настроек.
        _ = mHost.Services.GetRequiredService<SettingsViewModel>();

        Views.MainView window = mHost.Services.GetRequiredService<Views.MainView>();
        window.Show();

        base.OnStartup(e);
    }

    protected override async void OnExit(ExitEventArgs e)
    {
        await mHost.StopAsync();
        mHost.Dispose();
        Log.CloseAndFlush();

        base.OnExit(e);
    }
}
