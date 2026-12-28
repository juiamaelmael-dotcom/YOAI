namespace OfflineAIAssistant.Models;

public sealed record ModelFitResult(
    bool HasEnoughStorage,
    long RequiredStorageBytes,
    long? AvailableStorageBytes,
    bool MemoryLooksSufficient,
    long EstimatedMemoryBytes,
    long? AvailableMemoryBytes);
