using OfflineAIAssistant.Helpers;
using OfflineAIAssistant.Models;

namespace OfflineAIAssistant.Services.ModelManagement;

/// <summary>Quick checks before a model is handed to the AI engine; full hashing is a separate action.</summary>
public static class ModelLoadGate
{
    public static LoadDecision Evaluate(
        ManagedModel managed,
        DeviceCapabilityReport device,
        string requiredType = DBValues.ModelType.Chat)
    {
        var blocking = new List<string>();
        var warnings = new List<string>();
        var model = managed.Model;

        if (model.Format != DBValues.ModelFormat.Gguf)
        {
            blocking.Add($"The model format \"{model.Format}\" is not supported.");
        }

        if (model.ModelType != requiredType)
        {
            blocking.Add($"This is a \"{model.ModelType}\" model, not a \"{requiredType}\" model.");
        }

        if (model.Status != DBValues.ModelStatus.Installed)
        {
            blocking.Add("The model is not fully installed.");
        }

        switch (managed.FileState)
        {
            case ModelFileState.Missing:
                blocking.Add("The model file is missing. Download it again.");
                break;
            case ModelFileState.WrongSize:
                blocking.Add("The model file does not have the expected size, so it may be damaged. Remove it and download it again.");
                break;
        }

        if (string.IsNullOrEmpty(model.Sha256))
        {
            blocking.Add("The model has not been verified yet.");
        }

        if (device.Tier == DeviceTier.Unsupported)
        {
            blocking.Add("This phone is not supported for running AI models.");
        }

        var estimated = ModelFitChecker.EstimateMemoryBytes(model.SizeBytes);
        if (device.Info.AvailableRamBytes is long freeRam && freeRam < estimated)
        {
            warnings.Add(
                $"Your phone has little free memory right now ({ByteSizeFormatter.Format(freeRam)}). " +
                $"About {ByteSizeFormatter.Format(estimated)} is advisable. Close other apps first.");
        }

        if (managed.License is null)
        {
            warnings.Add("This model's license information is missing.");
        }
        else
        {
            var commercialUseWarning = managed.License.CommercialUse switch
            {
                DBValues.CommercialUse.Allowed => null,
                DBValues.CommercialUse.Restricted => "Commercial use is restricted",
                DBValues.CommercialUse.Prohibited => "Commercial use is prohibited",
                _ => "Commercial use is not confirmed"
            };
            if (commercialUseWarning is not null)
            {
                warnings.Add($"{commercialUseWarning} for the {managed.License.Name} license.");
            }
        }

        return new LoadDecision(blocking.Count == 0, blocking, warnings);
    }
}
