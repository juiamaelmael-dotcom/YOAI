namespace OfflineAIAssistant.Models;

/// <summary>An installed model together with its license and the state of its file on disk.</summary>
public sealed record ManagedModel(
    InstalledModel Model,
    License? License,
    ModelFileState FileState,
    long BytesOnDisk,
    long PartialBytes)
{
    public bool IsReady => Model.Status == DBValues.ModelStatus.Installed && FileState == ModelFileState.Present;
}
