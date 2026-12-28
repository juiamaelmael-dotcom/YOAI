using OfflineAIAssistant.Services.ModelManagement;

namespace OfflineAIAssistant.Services.Legal;

/// <param name="Version">The version shipped with the app, or null if it is not tied to one.</param>
/// <param name="Use">What the app uses it for, in plain words.</param>
public sealed record NoticeEntry(string Name, string? Version, string License, string Url, string Use);

/// <summary>
/// What the Legal screen shows. The libraries are listed by hand: when a package is added or its version changes in a .csproj,
/// update this list and Resources/Raw/THIRD_PARTY_NOTICES.txt. The models come from the model catalog, so they cannot get out of date.
/// Licenses were checked against each project's own LICENSE file or model card (see docs/Phase12-ReleaseGuide.md).
/// </summary>
public static class LegalCatalog
{
    public static IReadOnlyList<NoticeEntry> Libraries { get; } =
    [
        new("LLamaSharp", "0.30.0", "MIT", "https://github.com/SciSharp/LLamaSharp/blob/master/LICENSE",
            "Runs the AI models on the phone (.NET bindings)."),
        new("llama.cpp", "bundled in LLamaSharp.Backend.Cpu.Android 0.30.0", "MIT", "https://github.com/ggml-org/llama.cpp/blob/master/LICENSE",
            "The native engine that does the AI calculations."),
        new("PdfPig", "0.1.16", "Apache-2.0", "https://github.com/UglyToad/PdfPig/blob/master/LICENSE",
            "Reads the text of PDF documents."),
        new("Google ML Kit Text Recognition", "16.0.1", "ML Kit Terms of Service", "https://developers.google.com/ml-kit/terms",
            "Recognizes text from JPEG and PNG images on the device."),
        new("SQLite", null, "Public domain", "https://www.sqlite.org/copyright.html",
            "Stores conversations, documents and memory on the phone."),
        new("Microsoft.Data.Sqlite", "11.0.0", "MIT", "https://github.com/dotnet/efcore/blob/main/LICENSE.txt",
            ".NET access to SQLite."),
        new("SQLitePCLRaw", null, "Apache-2.0", "https://github.com/ericsink/SQLitePCL.raw/blob/master/LICENSE.TXT",
            "Loads the native SQLite library (used by Microsoft.Data.Sqlite)."),
        new(".NET Community Toolkit (CommunityToolkit.Mvvm)", "8.4.2", "MIT", "https://github.com/CommunityToolkit/dotnet/blob/main/License.md",
            "Helper code for the app's screens."),
        new(".NET MAUI", null, "MIT", "https://github.com/dotnet/maui/blob/main/LICENSE.txt",
            "The app framework."),
        new(".NET runtime libraries", null, "MIT", "https://github.com/dotnet/runtime/blob/main/LICENSE.TXT",
            "The .NET platform the app runs on."),
    ];

    /// <summary>The AI models the app can download. Taken from the model catalog.</summary>
    public static IReadOnlyList<NoticeEntry> Models =>
        ModelCatalog.All
            .Select(entry => new NoticeEntry(
                $"{entry.DisplayName} ({entry.Quantization})",
                null,
                entry.LicenseName,
                entry.LicenseUrl,
                $"{(entry.ModelType == "embedding" ? "Document search" : "Chat")} model, downloaded from {entry.SourceName}."))
            .ToList();

    /// <summary>The privacy facts shown in the app. They must match docs/PRIVACY_POLICY.md and what the app really does.</summary>
    public static IReadOnlyList<string> PrivacyPoints { get; } =
    [
        "Your conversations, documents, search index and remembered facts are stored only on this phone, in the app's private storage.",
        "The app does not use accounts, advertising, analytics or crash reporting, and it does not send your data anywhere.",
        "Image OCR uses Google ML Kit Text Recognition on this device; imported images and recognized text are not uploaded.",
        "Chatting, document search, image OCR and memory work without an internet connection once a model has been downloaded.",
        "The only network use is downloading an AI model, when you ask for it. The model files come from Hugging Face, which can see your IP address and which file you download.",
        "You can delete any conversation, document or memory in the app. Uninstalling the app removes everything it stored.",
        "The AI can make mistakes. Check important answers.",
    ];
}
