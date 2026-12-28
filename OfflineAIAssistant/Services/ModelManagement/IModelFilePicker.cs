namespace OfflineAIAssistant.Services.ModelManagement;

public interface IModelFilePicker
{
    /// <summary>Opens the system file picker. Returns null if the user cancels.</summary>
    Task<PickedModelFile?> PickAsync();
}
