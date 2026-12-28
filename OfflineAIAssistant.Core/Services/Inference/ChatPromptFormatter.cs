using System.Text;
using OfflineAIAssistant.Models;

namespace OfflineAIAssistant.Services.Inference;

public static class ChatPromptFormatter
{
    private const string EmptyThinkBlock = "<think>\n\n</think>\n\n";

    /// <summary>Text that ends a model turn. The engine stops when it sees one of these.</summary>
    public static IReadOnlyList<string> StopSequences { get; } = ["<|im_end|>", "<|endoftext|>"];

    /// <summary>The whole prompt for a conversation, ending where the model's reply begins.</summary>
    public static string Format(IReadOnlyList<ChatTurn> turns, PromptFormat format, string? systemPrompt = null)
    {
        var builder = new StringBuilder();

        var hasSystemTurn = turns.Any(t => t.Role == DBValues.MessageRole.System);
        if (!hasSystemTurn && !string.IsNullOrWhiteSpace(systemPrompt))
        {
            AppendTurn(builder, DBValues.MessageRole.System, systemPrompt, format);
        }

        foreach (var turn in turns)
        {
            AppendTurn(builder, turn.Role, turn.Content, format);
        }

        AppendAssistantOpening(builder, format);
        return builder.ToString();
    }

    /// <summary>
    /// What to add to a conversation the model has already read, when the user sends another message.
    /// It starts with the end-of-turn marker the model stopped on (the engine does not keep that marker in memory).
    /// </summary>
    public static string FormatContinuation(ChatTurn userTurn, PromptFormat format)
    {
        var builder = new StringBuilder();
        builder.Append("<|im_end|>\n");
        AppendTurn(builder, userTurn.Role, userTurn.Content, format);
        AppendAssistantOpening(builder, format);
        return builder.ToString();
    }

    private static void AppendTurn(StringBuilder builder, string role, string content, PromptFormat format)
    {
        builder.Append("<|im_start|>").Append(role).Append('\n');

        if (role == DBValues.MessageRole.Assistant && format == PromptFormat.ChatMlNoThink)
        {
            builder.Append(EmptyThinkBlock);
        }

        builder.Append(content.Trim()).Append("<|im_end|>\n");
    }

    private static void AppendAssistantOpening(StringBuilder builder, PromptFormat format)
    {
        builder.Append("<|im_start|>assistant\n");

        if (format == PromptFormat.ChatMlNoThink)
        {
            builder.Append(EmptyThinkBlock);
        }
    }
}
