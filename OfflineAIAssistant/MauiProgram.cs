using System.Net.Http.Headers;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Storage;
using OfflineAIAssistant.Data;
using OfflineAIAssistant.Models;
using OfflineAIAssistant.Repositories;
using OfflineAIAssistant.Services.Device;
using OfflineAIAssistant.Services.Dialogs;
using OfflineAIAssistant.Services.Chat;
using OfflineAIAssistant.Services.Documents;
using OfflineAIAssistant.Services.Inference;
using OfflineAIAssistant.Services.Memory;
using OfflineAIAssistant.Services.ModelManagement;
using OfflineAIAssistant.Services.Navigation;
using OfflineAIAssistant.Services.Rag;
using OfflineAIAssistant.Services.Setup;
using OfflineAIAssistant.Services.Theme;
#if ANDROID
using OfflineAIAssistant.Platforms.Android.Services;
#endif
using OfflineAIAssistant.ViewModels;
using OfflineAIAssistant.Views;

namespace OfflineAIAssistant;

public static class MauiProgram
{
    private const string DatabaseFileName = "offline_ai.db";

    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
            });

        RegisterServices(builder.Services);
        RegisterDatabase(builder.Services);
        RegisterDocumentServices(builder.Services);
        RegisterModelManagement(builder.Services);
        RegisterInference(builder.Services);
        RegisterViewModels(builder.Services);
        RegisterPages(builder.Services);

#if DEBUG
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }

    // Singleton: one shared instance for the whole app.
    private static void RegisterServices(IServiceCollection services)
    {
        services.AddSingleton<INavigationService, ShellNavigationService>();
        services.AddSingleton<IDialogService, DialogService>();
        services.AddSingleton<IPromptService, PromptService>();
        services.AddSingleton<ChatRequestBuilder>();
        services.AddSingleton<IMemoryService, MemoryService>();
        services.AddSingleton<MemoryCommandHandler>();
        services.AddSingleton<ChatContextResetter>();
        services.AddSingleton<ICurrentConversationState, CurrentConversationState>();
        services.AddSingleton<IThemeService, ThemeService>();
        services.AddSingleton<ISetupStateService, SetupStateService>();

        // Platform-specific implementation: only compiled for Android.
#if ANDROID
        services.AddSingleton<IDeviceInfoProvider, AndroidDeviceInfoProvider>();
#endif
        services.AddSingleton<IDeviceCapabilityManager, DeviceCapabilityManager>();
    }

    private static void RegisterDatabase(IServiceCollection services)
    {
        // The database file lives in the app's private storage.
        services.AddSingleton<IDbConnectionFactory>(_ =>
            new SqliteConnectionFactory(Path.Combine(FileSystem.AppDataDirectory, DatabaseFileName)));

        services.AddSingleton(sp => new DatabaseMigrator(sp.GetRequiredService<IDbConnectionFactory>()));
        services.AddSingleton<DatabaseDiagnosticsService>();

        services.AddSingleton<ILicenseRepository, LicenseRepository>();
        services.AddSingleton<IInstalledModelRepository, InstalledModelRepository>();
        services.AddSingleton<IConversationRepository, ConversationRepository>();
        services.AddSingleton<IMessageRepository, MessageRepository>();
        services.AddSingleton<IDocumentRepository, DocumentRepository>();
        services.AddSingleton<IMemoryRepository, MemoryRepository>();
    }

    private static void RegisterDocumentServices(IServiceCollection services)
    {
        services.AddSingleton(new DocumentStorageOptions(FileSystem.AppDataDirectory));
        services.AddSingleton<IDocumentTextExtractor>(new PlainTextExtractor(DBValues.DocumentType.Txt));
        services.AddSingleton<IDocumentTextExtractor>(new PlainTextExtractor(DBValues.DocumentType.MarkDown));
        services.AddSingleton<IDocumentTextExtractor, PdfTextExtractor>();
        services.AddSingleton<IDocumentTextExtractor>(new ImageTextExtractor(DBValues.DocumentType.Jpeg));
        services.AddSingleton<IDocumentTextExtractor>(new ImageTextExtractor(DBValues.DocumentType.Png));
        services.AddSingleton<IDocumentImporter, DocumentImporter>();
        services.AddSingleton<IDocumentManager, DocumentManager>();
        services.AddSingleton<IDocumentFilePicker, DocumentFilePicker>();
        services.AddSingleton<IChatImagePicker, ChatImagePicker>();
        services.AddSingleton<IChunkRepository, ChunkRepository>();
        services.AddSingleton<IEmbeddingBackend, LlamaSharpEmbeddingBackend>();
        services.AddSingleton<IEmbeddingService, EmbeddingService>();
        services.AddSingleton<IDocumentIndexer, DocumentIndexer>();
        services.AddSingleton<IDocumentRetriever, DocumentRetriever>();
    }

    private static void RegisterModelManagement(IServiceCollection services)
    {
        // One shared HttpClient. No overall timeout: a large download takes as long as it takes,
        // and the downloader detects stalled connections itself.
        services.AddSingleton(_ => CreateHttpClient());

        services.AddSingleton(_ => new ModelStorageOptions(FileSystem.AppDataDirectory));
        services.AddSingleton<IModelDownloader>(sp => new ModelDownloader(sp.GetRequiredService<HttpClient>()));
        services.AddSingleton<IModelInstaller, ModelInstaller>();
        services.AddSingleton<IModelManager, ModelManager>();
        services.AddSingleton<IModelFilePicker, ModelFilePicker>();
#if ANDROID
        services.AddSingleton<IBackgroundWorkService, AndroidBackgroundWorkService>();
#endif
    }

    private static void RegisterInference(IServiceCollection services)
    {
        services.AddSingleton<IInferenceBackend, LlamaSharpBackend>();
        services.AddSingleton<IInferenceService, InferenceService>();
    }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("OfflineAIAssistant", "1.0"));
        return client;
    }

    // Transient: a fresh instance each time one is requested.
    private static void RegisterViewModels(IServiceCollection services)
    {
        services.AddTransient<StartupViewModel>();
        services.AddTransient<SetupWizardViewModel>();
        services.AddTransient<ChatViewModel>();
        services.AddTransient<DocumentsViewModel>();
        services.AddTransient<MemoryViewModel>();
        services.AddTransient<ModelsViewModel>();
        services.AddTransient<SettingsViewModel>();
        services.AddTransient<LegalViewModel>();
        services.AddTransient<AboutViewModel>();
        services.AddTransient<DeviceCompatibilityViewModel>();
    }

    private static void RegisterPages(IServiceCollection services)
    {
        services.AddTransient<StartupPage>();
        services.AddTransient<SetupWizardPage>();
        services.AddTransient<ChatPage>();
        services.AddTransient<DocumentsPage>();
        services.AddTransient<MemoryPage>();
        services.AddTransient<ModelsPage>();
        services.AddTransient<SettingsPage>();
        services.AddTransient<LegalPage>();
        services.AddTransient<AboutPage>();
        services.AddTransient<DeviceCompatibilityPage>();
    }
}
