using System.Diagnostics;
using System.Diagnostics.Metrics;
using Orchestra.Domain.Enums;

namespace Orchestra.Infrastructure.Services;

public sealed class AIUsageMetrics : IDisposable
{
    private readonly Meter _meter;
    private readonly Counter<long> _inputTokens;
    private readonly Counter<long> _outputTokens;
    private readonly Counter<long> _apiCalls;
    private readonly Histogram<double> _durationMs;
    private readonly Counter<double> _costUsd;

    public AIUsageMetrics(IMeterFactory meterFactory)
    {
        _meter = meterFactory.Create("orchestra.ai.metrics");
        _inputTokens  = _meter.CreateCounter<long>("ai.usage.input_tokens",  "tokens", "Total input tokens consumed");
        _outputTokens = _meter.CreateCounter<long>("ai.usage.output_tokens", "tokens", "Total output tokens generated");
        _apiCalls     = _meter.CreateCounter<long>("ai.usage.api_calls",     "calls",  "Total AI API calls made");
        _durationMs   = _meter.CreateHistogram<double>("ai.usage.duration_ms", "ms",   "API call duration");
        _costUsd      = _meter.CreateCounter<double>("ai.usage.cost_usd",    "USD",    "Estimated cost in USD");
    }

    public void Record(
        string model,
        AIUsageProvider provider,
        long? inputTokens,
        long? outputTokens,
        long? durationMs,
        decimal? costUsd)
    {
        var tags = new TagList
        {
            { "model",    model },
            { "provider", provider.ToString() }
        };

        if (inputTokens.HasValue)  _inputTokens.Add(inputTokens.Value,  tags);
        if (outputTokens.HasValue) _outputTokens.Add(outputTokens.Value, tags);

        _apiCalls.Add(1, tags);

        if (durationMs.HasValue) _durationMs.Record(durationMs.Value, tags);
        if (costUsd.HasValue)    _costUsd.Add((double)costUsd.Value,  tags);
    }

    public void Dispose() => _meter.Dispose();
}
