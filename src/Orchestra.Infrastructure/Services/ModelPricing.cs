using System.Text.RegularExpressions;

namespace Orchestra.Infrastructure.Services;

public static class ModelPricing
{
    private static readonly Dictionary<string, (decimal InputPer1M, decimal OutputPer1M)> Rates = new(StringComparer.OrdinalIgnoreCase)
    {
        ["gpt-4o"]           = (2.50m,  10.00m),
        ["gpt-4o-mini"]      = (0.15m,   0.60m),
        ["gpt-4.1"]          = (2.00m,   8.00m),
        ["gpt-4.1-mini"]     = (0.40m,   1.60m),
        ["gpt-4.1-nano"]     = (0.10m,   0.40m),
        ["claude-haiku-4.5"] = (0.25m,   1.25m),
        ["claude-3-haiku"]   = (0.25m,   1.25m),
    };

    // Strips vendor prefix (e.g. "anthropic.") and date-version suffix (e.g. "-2025-04-14" or "-20250414")
    private static readonly Regex DateSuffix = new(@"-\d{4}-?\d{2}-?\d{2}$", RegexOptions.Compiled);

    private static string Normalize(string modelId)
    {
        var dotIndex = modelId.IndexOf('.');
        var name = dotIndex >= 0 ? modelId[(dotIndex + 1)..] : modelId;
        return DateSuffix.Replace(name, string.Empty);
    }

    public static decimal? EstimateCost(string? modelId, long? inputTokens, long? outputTokens)
    {
        if (modelId is null || inputTokens is null || outputTokens is null)
            return null;

        var key = Normalize(modelId);
        if (!Rates.TryGetValue(key, out var rate))
            return null;

        return (inputTokens.Value * rate.InputPer1M + outputTokens.Value * rate.OutputPer1M) / 1_000_000m;
    }
}
