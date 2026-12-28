namespace OfflineAIAssistant.Services.Documents;

public interface IChatImagePicker
{
    Task<PickedDocument?> PickAsync();
}

/// <summary>Opens the Android system picker for one JPEG or PNG photo.</summary>
public sealed class ChatImagePicker : IChatImagePicker
{
    private static readonly FilePickerFileType ImageTypes = new(
        new Dictionary<DevicePlatform, IEnumerable<string>>
        {
            [DevicePlatform.Android] = new[] { "image/jpeg", "image/png" },
        });

    public async Task<PickedDocument?> PickAsync()
    {
        var result = await FilePicker.Default.PickAsync(new PickOptions
        {
            PickerTitle = "Choose a photo to read",
            FileTypes = ImageTypes,
        });

        return result is null
            ? null
            : new PickedDocument(result.FileName, () => result.OpenReadAsync());
    }
}
