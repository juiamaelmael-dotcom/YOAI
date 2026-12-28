namespace OfflineAIAssistant.Models;

public enum MemoryPressure
{
    /// <summary>The app left the screen: keep active generation running and keep the model loaded.</summary>
    AppBackgrounded,

    /// <summary>Android is short of memory: stop generating and unload the model.</summary>
    MemoryLow
}
