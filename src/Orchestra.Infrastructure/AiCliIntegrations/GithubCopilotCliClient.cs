using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using GitHub.Copilot.SDK;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using Orchestra.Application.Common.Interfaces;
using Orchestra.Domain.Entities;
using Orchestra.Domain.Enums;
using Orchestra.Infrastructure.Services;

namespace Orchestra.Infrastructure.AiCliIntegrations;

public sealed class GithubCopilotCliClient : IAiCliClient
{
    private static readonly IList<string> FullToolSet = ["read", "write", "shell"];
    private static readonly IList<string> ReadOnlyToolSet = ["read"];

    private readonly CopilotClient _copilotClient;
    private readonly string? _modelId;
    private readonly string? _reasoningEffort;
    private readonly IList<string> _allowedTools;
    private readonly ILogger? _logger;
    private readonly AIUsageMetrics? _metrics;

    private GithubCopilotCliClient(CopilotClient copilotClient, string? modelId, string? reasoningEffort, IList<string> allowedTools, ILogger? logger = null, AIUsageMetrics? metrics = null)
    {
        _copilotClient = copilotClient;
        _modelId = modelId;
        _reasoningEffort = reasoningEffort;
        _allowedTools = allowedTools;
        _logger = logger;
        _metrics = metrics;
    }

    public static async Task<GithubCopilotCliClient> CreateAsync(
        string? githubToken,
        bool useLoggedInUser,
        string workingDirectory,
        string? modelId = null,
        string? cliPath = null,
        string? reasoningEffort = null,
        AIUsageMetrics? metrics = null,
        CancellationToken cancellationToken = default)
    {
        var copilotClient = new CopilotClient(new CopilotClientOptions
        {
            GitHubToken = useLoggedInUser ? null : githubToken,
            UseLoggedInUser = useLoggedInUser,
            Cwd = workingDirectory,
            CliArgs = ["--autopilot"],
            CliPath = cliPath
        });

        await copilotClient.StartAsync(cancellationToken);
        return new GithubCopilotCliClient(copilotClient, modelId, reasoningEffort, FullToolSet, metrics: metrics);
    }

    public static async Task<GithubCopilotCliClient> CreateReadOnlyAsync(
        string? githubToken,
        bool useLoggedInUser,
        string workingDirectory,
        string? modelId = null,
        string? cliPath = null,
        string? reasoningEffort = null,
        AIUsageMetrics? metrics = null,
        CancellationToken cancellationToken = default)
    {
        var copilotClient = new CopilotClient(new CopilotClientOptions
        {
            GitHubToken = useLoggedInUser ? null : githubToken,
            UseLoggedInUser = useLoggedInUser,
            Cwd = workingDirectory,
            CliArgs = ["--autopilot"],
            CliPath = cliPath
        });

        await copilotClient.StartAsync(cancellationToken);
        return new GithubCopilotCliClient(copilotClient, modelId, reasoningEffort, ReadOnlyToolSet, metrics: metrics);
    }

    public AIAgent AsAgent(string? instructions, string name, IReadOnlyList<string>? skillDirectories = null, IReadOnlyList<string>? skillNames = null)
    {
        var config = BuildSessionConfig(instructions, name, _allowedTools, skillDirectories: skillDirectories, skillNames: skillNames);
        return _copilotClient
            .AsAIAgent(sessionConfig: config, name: name)
            .AsBuilder()
            .UseOpenTelemetry(sourceName: "Experimental.Microsoft.Agents.AI")
            .Build();
    }

    public AIAgent AsReadOnlyAgent(string? instructions, string name, IReadOnlyList<string>? skillDirectories = null, IReadOnlyList<string>? skillNames = null)
    {
        var config = BuildSessionConfig(instructions, name, ReadOnlyToolSet, skillDirectories: skillDirectories, skillNames: skillNames);
        return _copilotClient
            .AsAIAgent(sessionConfig: config, name: name)
            .AsBuilder()
            .UseOpenTelemetry(sourceName: "Experimental.Microsoft.Agents.AI")
            .Build();
    }

    /// <summary>
    /// Executes a prompt on a new CLI session, writing job step notifications for tool calls
    /// and assistant messages as they arrive via session events.
    /// </summary>
    public async Task<string> RunWithTrackingAsync(
        string prompt,
        string? instructions,
        string name,
        IJobStepWriter stepWriter,
        Guid jobId,
        Guid workspaceId,
        IReadOnlyList<AIFunction>? customTools = null,
        IReadOnlyList<string>? skillDirectories = null,
        IReadOnlyList<string>? skillNames = null,
        IAIUsageDataAccess? usageDataAccess = null,
        Guid? agentId = null,
        CancellationToken cancellationToken = default)
    {
        var config = BuildSessionConfig(instructions, name, _allowedTools, customTools, skillDirectories, skillNames);
        var toolStartTimes = new ConcurrentDictionary<string, (string ToolName, Stopwatch Timer)>();

        await using var session = await _copilotClient.CreateSessionAsync(config, cancellationToken);

        using var _ = session.On(evt => HandleSessionEvent(evt, stepWriter, jobId, workspaceId, toolStartTimes, usageDataAccess, _metrics, agentId, _logger, cancellationToken));

        var response = await session.SendAndWaitAsync(
            new MessageOptions { Prompt = prompt },
            timeout: TimeSpan.FromMinutes(120),
            cancellationToken: cancellationToken);

        return response?.Data.Content;
    }

    private SessionConfig BuildSessionConfig(string? instructions, string name, IList<string> tools, IReadOnlyList<AIFunction>? customTools = null, IReadOnlyList<string>? skillDirectories = null, IReadOnlyList<string>? skillNames = null)
    {
        var agentConfig = new CustomAgentConfig
        {
            Name = name,
            Prompt = instructions ?? string.Empty,
            Tools = tools
        };

        if (skillNames?.Count > 0)
            agentConfig.Skills = skillNames.ToList();

        var config = new SessionConfig
        {
            OnPermissionRequest = PermissionHandler.ApproveAll,
            CustomAgents = [agentConfig],
            Agent = name
        };

        if (skillDirectories?.Count > 0)
            config.SkillDirectories = skillDirectories.ToList();

        if (_modelId is not null)
            config.Model = _modelId;

        if (_reasoningEffort is not null)
            config.ReasoningEffort = _reasoningEffort;

        if (customTools?.Count > 0)
        {
            config.Tools = customTools.ToList();
            foreach (var toolName in customTools.Select(t => t.Name).ToList()){
                agentConfig.Tools.Add(toolName);
            }
        }

        return config;
    }

    private static void HandleSessionEvent(
        SessionEvent evt,
        IJobStepWriter stepWriter,
        Guid jobId,
        Guid workspaceId,
        ConcurrentDictionary<string, (string ToolName, Stopwatch Timer)> toolStartTimes,
        IAIUsageDataAccess? usageDataAccess,
        AIUsageMetrics? metrics,
        Guid? agentId,
        ILogger? logger,
        CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
            return;

        switch (evt)
        {
            case ToolExecutionStartEvent startEvt:
                HandleToolStart(startEvt, stepWriter, jobId, workspaceId, toolStartTimes, logger, cancellationToken);
                break;

            case ToolExecutionCompleteEvent completeEvt:
                HandleToolComplete(completeEvt, stepWriter, jobId, workspaceId, toolStartTimes, logger, cancellationToken);
                break;

            case AssistantMessageEvent messageEvt when messageEvt.Data?.Content is { Length: > 0 } content:
                FireAndForget(stepWriter.WriteAsync(jobId, workspaceId, JobStepType.ThinkingMessage, content: content, cancellationToken: cancellationToken), logger);
                break;

            case AssistantUsageEvent usageEvt when usageDataAccess is not null:
                HandleAssistantUsage(usageEvt, usageDataAccess, metrics, jobId, agentId, logger, cancellationToken);
                break;

            case SessionShutdownEvent shutdownEvt when usageDataAccess is not null:
                HandleSessionShutdown(shutdownEvt, usageDataAccess, jobId, agentId, logger, cancellationToken);
                break;

            case SessionUsageInfoEvent usageInfoEvt when usageDataAccess is not null:
                HandleSessionUsageInfo(usageInfoEvt, usageDataAccess, jobId, agentId, logger, cancellationToken);
                break;

            case ModelCallFailureEvent failureEvt:
                logger?.LogWarning("Copilot model call failure: model={Model} error={Error}",
                    failureEvt.Data?.Model, failureEvt.Data?.ErrorMessage);
                break;
        }
    }

    private static void HandleToolStart(
        ToolExecutionStartEvent startEvt,
        IJobStepWriter stepWriter,
        Guid jobId,
        Guid workspaceId,
        ConcurrentDictionary<string, (string ToolName, Stopwatch Timer)> toolStartTimes,
        ILogger? logger,
        CancellationToken cancellationToken)
    {
        var toolName = startEvt.Data?.ToolName ?? "unknown";
        var toolCallId = startEvt.Data?.ToolCallId ?? string.Empty;
        var argsJson = SerializeArguments(startEvt.Data?.Arguments);

        if (!string.IsNullOrEmpty(toolCallId))
            toolStartTimes[toolCallId] = (toolName, Stopwatch.StartNew());

        FireAndForget(stepWriter.WriteAsync(jobId, workspaceId, JobStepType.ToolCallStarted,
            content: argsJson, toolName: toolName, isJson: true, cancellationToken: cancellationToken), logger);
    }

    private static void HandleToolComplete(
        ToolExecutionCompleteEvent completeEvt,
        IJobStepWriter stepWriter,
        Guid jobId,
        Guid workspaceId,
        ConcurrentDictionary<string, (string ToolName, Stopwatch Timer)> toolStartTimes,
        ILogger? logger,
        CancellationToken cancellationToken)
    {
        var toolCallId = completeEvt.Data?.ToolCallId ?? string.Empty;
        toolStartTimes.TryRemove(toolCallId, out var startEntry);

        var toolName = startEntry.ToolName ?? "unknown";
        var durationMs = startEntry.Timer?.ElapsedMilliseconds;
        var resultJson = SerializeResult(completeEvt.Data?.Result);
        var isError = completeEvt.Data?.Success == false;

        FireAndForget(stepWriter.WriteAsync(jobId, workspaceId, JobStepType.ToolCallCompleted,
            content: resultJson, toolName: toolName, isJson: true,
            durationMs: durationMs, isError: isError, cancellationToken: cancellationToken), logger);
    }

    private static string? SerializeArguments(object? arguments)
    {
        if (arguments is null) return null;
        try { return JsonSerializer.Serialize(arguments); }
        catch { return arguments.ToString(); }
    }

    private static string? SerializeResult(object? result)
    {
        if (result is null) return null;
        try { return JsonSerializer.Serialize(result); }
        catch { return result.ToString(); }
    }

    private static void FireAndForget(Task task, ILogger? logger) =>
        task.ContinueWith(
            t => logger?.LogWarning(t.Exception, "Failed to write job step"),
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default);

#pragma warning disable GHCP001
    private static void HandleAssistantUsage(
        AssistantUsageEvent evt,
        IAIUsageDataAccess usageDataAccess,
        AIUsageMetrics? metrics,
        Guid jobId,
        Guid? agentId,
        ILogger? logger,
        CancellationToken cancellationToken)
    {
        var data = evt.Data;
        if (data is null) return;

        var model = data.Model ?? "unknown";
        long? inputTokens = data.InputTokens.HasValue ? (long)data.InputTokens.Value : null;
        long? outputTokens = data.OutputTokens.HasValue ? (long)data.OutputTokens.Value : null;
        long? durationMs = (long)data.Duration;
        var estimatedCostUsd = ModelPricing.EstimateCost(model, inputTokens, outputTokens);

        var record = AIUsageRecord.Create(
            model: model,
            provider: AIUsageProvider.CopilotCli,
            jobId: jobId,
            agentId: agentId,
            inputTokens: inputTokens,
            outputTokens: outputTokens,
            reasoningTokens: data.ReasoningTokens.HasValue ? (long)data.ReasoningTokens.Value : null,
            cacheReadTokens: data.CacheReadTokens.HasValue ? (long)data.CacheReadTokens.Value : null,
            cacheWriteTokens: data.CacheWriteTokens.HasValue ? (long)data.CacheWriteTokens.Value : null,
            nanoAiu: data.Cost,
            estimatedCostUsd: estimatedCostUsd,
            apiCallDurationMs: durationMs,
            initiator: data.Initiator);

        FireAndForgetUsage(usageDataAccess.CreateAsync(record, cancellationToken), logger);
        metrics?.Record(model, AIUsageProvider.CopilotCli, inputTokens, outputTokens, durationMs, estimatedCostUsd);
    }

    private static void HandleSessionShutdown(
        SessionShutdownEvent evt,
        IAIUsageDataAccess usageDataAccess,
        Guid jobId,
        Guid? agentId,
        ILogger? logger,
        CancellationToken cancellationToken)
    {
        var data = evt.Data;
        if (data is null) return;

        var codeChanges = data.CodeChanges;
        string? filesModifiedJson = null;
        if (codeChanges?.FilesModified is { Length: > 0 } files)
            filesModifiedJson = JsonSerializer.Serialize(files);

        var record = AIUsageRecord.Create(
            model: data.CurrentModel ?? "unknown",
            provider: AIUsageProvider.CopilotCli,
            jobId: jobId,
            agentId: agentId,
            nanoAiu: data.TotalNanoAiu,
            linesAdded: codeChanges is not null ? (int)codeChanges.LinesAdded : null,
            linesRemoved: codeChanges is not null ? (int)codeChanges.LinesRemoved : null,
            filesModified: filesModifiedJson);

        FireAndForgetUsage(usageDataAccess.CreateAsync(record, cancellationToken), logger);
    }
#pragma warning restore GHCP001

    private static void HandleSessionUsageInfo(
        SessionUsageInfoEvent evt,
        IAIUsageDataAccess usageDataAccess,
        Guid jobId,
        Guid? agentId,
        ILogger? logger,
        CancellationToken cancellationToken)
    {
        // Context pressure info — stored for DB analytics only, no UI alert this phase.
        // Not persisted as a usage record since it doesn't represent a model call.
    }

    private static void FireAndForgetUsage(Task task, ILogger? logger) =>
        task.ContinueWith(
            t => logger?.LogWarning(t.Exception, "Failed to write AI usage record"),
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default);

    public async ValueTask DisposeAsync()
        => await _copilotClient.DisposeAsync();
}

