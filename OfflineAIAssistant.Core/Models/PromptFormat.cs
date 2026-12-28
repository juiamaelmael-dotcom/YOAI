namespace OfflineAIAssistant.Models;

/// <summary>How a conversation is turned into the text the model reads.</summary>
public enum PromptFormat
{
    /// <summary>ChatML: each message is wrapped in &lt;|im_start|&gt;role ... &lt;|im_end|&gt;.</summary>
    ChatMl,

    /// <summary>ChatML plus an empty thinking block, for Qwen3.5 models running with thinking off.</summary>
    ChatMlNoThink
}
