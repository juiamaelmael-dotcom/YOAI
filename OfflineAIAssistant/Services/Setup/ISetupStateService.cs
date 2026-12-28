namespace OfflineAIAssistant.Services.Setup;

public interface ISetupStateService
{
    bool IsCompleted { get; }
    void MarkCompleted();
}
