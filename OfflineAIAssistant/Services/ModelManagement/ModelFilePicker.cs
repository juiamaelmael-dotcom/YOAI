namespace OfflineAIAssistant.Services.ModelManagement;

public sealed class ModelFilePicker : IModelFilePicker
{
    public async Task<PickedModelFile?> PickAsync()
    {
        var result = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "Choose a model file (.gguf)" });
        return result is null ? null : new PickedModelFile(result.FileName, () => result.OpenReadAsync());
    }
}
