namespace OfflineAIAssistant.Models;

public sealed record InstallProgress(InstallStage Stage, long BytesDone, long BytesTotal)
{
    public double Fraction => BytesTotal <= 0 ? 0 : Math.Min(1.0, (double)BytesDone / BytesTotal);
}
