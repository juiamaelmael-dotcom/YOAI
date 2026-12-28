namespace OfflineAIAssistant.Services.ModelManagement;

public interface IBackgroundWorkService
{
    void Start(string activityName);
    void UpdateProgress(long bytesDone, long bytesTotal, string status);
    void Stop();
}
