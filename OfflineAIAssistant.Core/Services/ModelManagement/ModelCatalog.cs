using OfflineAIAssistant.Models;

namespace OfflineAIAssistant.Services.ModelManagement;

/// <summary>
/// The models the app can download. Chat models are offered by the Setup Wizard; the embedding model
/// (used for document search) is offered on the Models tab. Add entries only with verified size, hash and license.
/// </summary>
public static class ModelCatalog
{
    public static IReadOnlyList<ModelCatalogEntry> All { get; } =
    [
        new ModelCatalogEntry(
            Id: "qwen3.5-0.8b-q4_0",
            Label: "Fast",
            DisplayName: "Qwen3.5 0.8B",
            Description: "Quick answers and a small download. Answers are shorter and less detailed. A good choice for most phones.",
            Quantization: "Q4_0",
            FileName: "Qwen3.5-0.8B-Q4_0.gguf",
            DownloadUrl: "https://huggingface.co/ggml-org/Qwen3.5-0.8B-GGUF/resolve/main/Qwen3.5-0.8B-Q4_0.gguf",
            SizeBytes: 563036064,
            Sha256: "57D1997790D1744FBA5B40A7317DF71EA5E2ACEE28C47E78F0CCE39C0703F8CF",
            LicenseName: "Apache-2.0",
            LicenseUrl: "https://www.apache.org/licenses/LICENSE-2.0",
            SourceName: "ggml-org on Hugging Face",
            PromptFormat: PromptFormat.ChatMlNoThink),

        new ModelCatalogEntry(
            Id: "qwen3.5-2b-q4_k_m",
            Label: "Balanced",
            DisplayName: "Qwen3.5 2B",
            Description: "Better answers, but slower and uses more memory. Best on newer phones with plenty of free memory.",
            Quantization: "Q4_K_M",
            FileName: "Qwen3.5-2B-Q4_K_M.gguf",
            DownloadUrl: "https://huggingface.co/lmstudio-community/Qwen3.5-2B-GGUF/resolve/main/Qwen3.5-2B-Q4_K_M.gguf",
            SizeBytes: 1270808032,
            Sha256: "0BFE35AFC9F05B7FAC3FA04925E051AC7939A42A8A17EA11AFC99701BEA826CC",
            LicenseName: "Apache-2.0",
            LicenseUrl: "https://www.apache.org/licenses/LICENSE-2.0",
            SourceName: "lmstudio-community on Hugging Face",
            PromptFormat: PromptFormat.ChatMlNoThink),

        new ModelCatalogEntry(
            Id: "qwen3.5-4b-q4_k_m",
            Label: "Advanced",
            DisplayName: "Qwen3.5 4B",
            Description: "More capable, but a large download and memory-heavy. Choose only on a newer phone with plenty of free memory.",
            Quantization: "Q4_K_M",
            FileName: "Qwen3.5-4B-Q4_K_M.gguf",
            DownloadUrl: "https://huggingface.co/lmstudio-community/Qwen3.5-4B-GGUF/resolve/main/Qwen3.5-4B-Q4_K_M.gguf",
            SizeBytes: 2707513696,
            Sha256: "25082A7DD3776CC3C741C6347D3BD04523F05796607B3FBC32FA3A25DFA1418C",
            LicenseName: "Apache-2.0",
            LicenseUrl: "https://www.apache.org/licenses/LICENSE-2.0",
            SourceName: "lmstudio-community on Hugging Face",
            PromptFormat: PromptFormat.ChatMlNoThink),

        new ModelCatalogEntry(
            Id: "nomic-embed-text-v1.5-q8_0",
            Label: "Document search",
            DisplayName: "Nomic Embed Text v1.5",
            Description: "A small helper that finds the right passages in your documents so the assistant can answer from them. English text. Only needed for document search.",
            Quantization: "Q8_0",
            FileName: "nomic-embed-text-v1.5.Q8_0.gguf",
            DownloadUrl: "https://huggingface.co/nomic-ai/nomic-embed-text-v1.5-GGUF/resolve/main/nomic-embed-text-v1.5.Q8_0.gguf",
            SizeBytes: 146146432,
            Sha256: "3E24342164B3D94991BA9692FDC0DD08E3FD7362E0AACC396A9A5C54A544C3B7",
            LicenseName: "Apache-2.0",
            LicenseUrl: "https://www.apache.org/licenses/LICENSE-2.0",
            SourceName: "nomic-ai on Hugging Face",
            ModelType: DBValues.ModelType.Embedding),
    ];

    /// <summary>The models the Setup Wizard offers.</summary>
    public static IReadOnlyList<ModelCatalogEntry> ChatModels { get; } =
        All.Where(entry => entry.ModelType == DBValues.ModelType.Chat).ToList();

    /// <summary>The models used for document search.</summary>
    public static IReadOnlyList<ModelCatalogEntry> EmbeddingModels { get; } =
        All.Where(entry => entry.ModelType == DBValues.ModelType.Embedding).ToList();

    /// <summary>The model preselected in the wizard.</summary>
    public static ModelCatalogEntry Default => ChatModels[0];

    /// <summary>Finds the entry whose file name matches (ignoring letter case), or null.</summary>
    public static ModelCatalogEntry? FindByFileName(string fileName) =>
        All.FirstOrDefault(e => string.Equals(e.FileName, fileName, StringComparison.OrdinalIgnoreCase));

    /// <summary>Like <see cref="FindByFileName"/>, but only chat models.</summary>
    public static ModelCatalogEntry? FindChatByFileName(string fileName) =>
        ChatModels.FirstOrDefault(e => string.Equals(e.FileName, fileName, StringComparison.OrdinalIgnoreCase));

    /// <summary>Finds an entry by its id (the same text stored as an installed model's name), or null.</summary>
    public static ModelCatalogEntry? FindById(string id) =>
        All.FirstOrDefault(e => string.Equals(e.Id, id, StringComparison.Ordinal));
}
