using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using GitHub.Copilot;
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
        ILogger? logger = null,
        CancellationToken cancellationToken = default)
    {
        var copilotClient = new CopilotClient(new CopilotClientOptions
        {
            GitHubToken = useLoggedInUser ? null : githubToken,
            UseLoggedInUser = useLoggedInUser,
            WorkingDirectory = workingDirectory,
            Connection = RuntimeConnection.ForStdio(cliPath, ["--autopilot"])
        });

        await copilotClient.StartAsync(cancellationToken);
        return new GithubCopilotCliClient(copilotClient, modelId, reasoningEffort, FullToolSet, logger, metrics);
    }

    public static async Task<GithubCopilotCliClient> CreateReadOnlyAsync(
        string? githubToken,
        bool useLoggedInUser,
        string workingDirectory,
        string? modelId = null,
        string? cliPath = null,
        string? reasoningEffort = null,
        AIUsageMetrics? metrics = null,
        ILogger? logger = null,
        CancellationToken cancellationToken = default)
    {
        var copilotClient = new CopilotClient(new CopilotClientOptions
        {
            GitHubToken = useLoggedInUser ? null : githubToken,
            UseLoggedInUser = useLoggedInUser,
            WorkingDirectory = workingDirectory,
            Connection = RuntimeConnection.ForStdio(cliPath, ["--autopilot"])
        });

        await copilotClient.StartAsync(cancellationToken);
        return new GithubCopilotCliClient(copilotClient, modelId, reasoningEffort, ReadOnlyToolSet, logger, metrics);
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
    /// Executes a prompt on a CLI session, writing job step notifications for tool calls
    /// and assistant messages as they arrive via session events. When <paramref name="existingSessionId"/>
    /// is provided, resumes that session (falling back to a fresh one if it was pruned/expired)
    /// instead of starting from scratch.
    /// </summary>
    public async Task<CliRunResult> RunWithTrackingAsync(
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
        string? existingSessionId = null,
        CancellationToken cancellationToken = default)
    {
        var toolStartTimes = new ConcurrentDictionary<string, (string ToolName, Stopwatch Timer)>();

        var session = await CreateOrResumeSessionAsync(
            existingSessionId, instructions, name, customTools, skillDirectories, skillNames, jobId, cancellationToken);
        var subscription = session.On<SessionEvent>(evt => HandleSessionEvent(
            evt,
            stepWriter,
            jobId,
            workspaceId,
            toolStartTimes,
            usageDataAccess,
            _metrics,
            agentId,
            _logger,
            cancellationToken));

        var usageMetrics = null as dynamic;
        try
        {
            var response = await session.SendAndWaitAsync(
                new MessageOptions { Prompt = prompt },
                timeout: TimeSpan.FromMinutes(120),
                cancellationToken: cancellationToken);

            // Capture code-change metrics while the session is still alive (idle after turn).
            // GetMetricsAsync must be called before DisposeAsync() closes the RPC channel.
            if (usageDataAccess is not null)
            {
#pragma warning disable GHCP001
                _logger?.LogInformation("[CopilotMetrics] Calling GetMetricsAsync for job={JobId}", jobId);
                try
                {
                    usageMetrics = await session.Rpc.Usage.GetMetricsAsync(cancellationToken);
                    string metricsType = (usageMetrics?.GetType()?.FullName as string) ?? "null";
                    string codeChangesSummary = usageMetrics?.CodeChanges is null
                        ? "null"
                        : (string)$"LinesAdded={usageMetrics?.CodeChanges?.LinesAdded} LinesRemoved={usageMetrics?.CodeChanges?.LinesRemoved} FilesModifiedCount={usageMetrics?.CodeChanges?.FilesModifiedCount}";
                    _logger?.LogInformation("[CopilotMetrics] GetMetricsAsync returned. Type={Type} CodeChanges={CodeChanges}", metricsType, codeChangesSummary);
                }
                catch (Exception ex)
                {
                    _logger?.LogWarning(ex, "[CopilotMetrics] GetMetricsAsync threw for job={JobId}: {Message}", jobId, ex.Message);
                }
#pragma warning restore GHCP001
            }
            else
            {
                _logger?.LogWarning("[CopilotMetrics] usageDataAccess is null — skipping metrics fetch for job={JobId}", jobId);
            }

            return new CliRunResult(response?.Data.Content, session.SessionId);
        }
        finally
        {
            try
            {
                await session.DisposeAsync();
            }
            finally
            {
                subscription.Dispose();
            }

            if (usageMetrics is not null && usageDataAccess is not null)
            {
                _logger?.LogInformation("[CopilotMetrics] Persisting code-change record for job={JobId}", jobId);
                try
                {
                    PersistCodeChangeMetrics(usageMetrics, usageDataAccess, _modelId, jobId, workspaceId, agentId, _logger);
                }
                catch (Exception ex)
                {
                    _logger?.LogWarning(ex, "[CopilotMetrics] PersistCodeChangeMetrics threw for job={JobId}: {Message}", jobId, ex.Message);
                }
            }
            else
            {
                _logger?.LogInformation("[CopilotMetrics] Skip persist — usageMetrics={MetricsNull} usageDataAccess={AccessNull} job={JobId}",
                    usageMetrics is null, usageDataAccess is null, jobId);
            }
        }
    }

    private SessionConfig BuildSessionConfig(string? instructions, string name, IList<string> tools, IReadOnlyList<AIFunction>? customTools = null, IReadOnlyList<string>? skillDirectories = null, IReadOnlyList<string>? skillNames = null)
        => BuildSessionConfig<SessionConfig>(instructions, name, tools, customTools, skillDirectories, skillNames);

    private TConfig BuildSessionConfig<TConfig>(string? instructions, string name, IList<string> tools, IReadOnlyList<AIFunction>? customTools = null, IReadOnlyList<string>? skillDirectories = null, IReadOnlyList<string>? skillNames = null)
        where TConfig : SessionConfigBase, new()
    {
        var agentConfig = new CustomAgentConfig
        {
            Name = name,
            Prompt = instructions ?? string.Empty,
            Tools = tools
        };

        if (skillNames?.Count > 0)
            agentConfig.Skills = skillNames.ToList();

        var config = new TConfig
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
            config.Tools = customTools.ToArray();
            foreach (var toolName in customTools.Select(t => t.Name).ToList()){
                agentConfig.Tools.Add(toolName);
            }
        }

        return config;
    }

    private async Task<CopilotSession> CreateOrResumeSessionAsync(
        string? existingSessionId,
        string? instructions,
        string name,
        IReadOnlyList<AIFunction>? customTools,
        IReadOnlyList<string>? skillDirectories,
        IReadOnlyList<string>? skillNames,
        Guid jobId,
        CancellationToken cancellationToken)
    {
        if (existingSessionId is not null)
        {
            var resumeConfig = BuildSessionConfig<ResumeSessionConfig>(instructions, name, _allowedTools, customTools, skillDirectories, skillNames);
            try
            {
                return await _copilotClient.ResumeSessionAsync(existingSessionId, resumeConfig, cancellationToken);
            }
            catch (InvalidOperationException ex)
            {
                _logger?.LogWarning(ex, "Failed to resume Copilot session {SessionId} for job={JobId}; starting a fresh session instead.", existingSessionId, jobId);
            }
        }

        var createConfig = BuildSessionConfig<SessionConfig>(instructions, name, _allowedTools, customTools, skillDirectories, skillNames);
        return await _copilotClient.CreateSessionAsync(createConfig, cancellationToken);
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
                HandleAssistantUsage(usageEvt, usageDataAccess, metrics, jobId, workspaceId, agentId, logger, cancellationToken);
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
    private static void PersistCodeChangeMetrics(
        dynamic usageMetrics,
        IAIUsageDataAccess usageDataAccess,
        string? modelId,
        Guid jobId,
        Guid workspaceId,
        Guid? agentId,
        ILogger? logger)
    {
        var codeChanges = usageMetrics?.CodeChanges;
        string codeChangesPresent = codeChanges is null ? "null" : "present";
        logger?.LogInformation("[CopilotMetrics] PersistCodeChangeMetrics: codeChanges={CodeChanges}", codeChangesPresent);
        if (codeChanges is null) return;

        int linesAdded = Convert.ToInt32(codeChanges.LinesAdded);
        int linesRemoved = Convert.ToInt32(codeChanges.LinesRemoved);
        int filesModifiedCount = Convert.ToInt32(codeChanges.FilesModifiedCount);
        logger?.LogInformation("[CopilotMetrics] Storing: LinesAdded={LinesAdded} LinesRemoved={LinesRemoved} FilesModified={FilesModified} model={Model}", linesAdded, linesRemoved, filesModifiedCount, modelId);

        var record = AIUsageRecord.Create(
            model: modelId ?? "unknown",
            provider: AIUsageProvider.CopilotCli,
            jobId: jobId,
            agentId: agentId,
            workspaceId: workspaceId,
            linesAdded: linesAdded,
            linesRemoved: linesRemoved,
            filesModified: filesModifiedCount > 0 ? filesModifiedCount.ToString() : null);

        // Use CancellationToken.None — the caller's token may be cancelled by the time finally runs.
        FireAndForgetUsage(usageDataAccess.CreateAsync(record, CancellationToken.None), logger);
    }
#pragma warning restore GHCP001

    private static void HandleAssistantUsage(
        AssistantUsageEvent evt,
        IAIUsageDataAccess usageDataAccess,
        AIUsageMetrics? metrics,
        Guid jobId,
        Guid workspaceId,
        Guid? agentId,
        ILogger? logger,
        CancellationToken cancellationToken)
    {
        var data = evt.Data;
        if (data is null) return;

        var model = data.Model ?? "unknown";
        long? inputTokens = data.InputTokens.HasValue ? (long)data.InputTokens.Value : null;
        long? outputTokens = data.OutputTokens.HasValue ? (long)data.OutputTokens.Value : null;
        long? durationMs = data.Duration.GetValueOrDefault().Milliseconds;
        var estimatedCostUsd = ModelPricing.EstimateCost(model, inputTokens, outputTokens);

#pragma warning disable GHCP001 // Type is for evaluation purposes only and is subject to change or removal in future updates. Suppress this diagnostic to proceed.
        var record = AIUsageRecord.Create(
            model: model,
            provider: AIUsageProvider.CopilotCli,
            jobId: jobId,
            agentId: agentId,
            workspaceId: workspaceId,
            inputTokens: inputTokens,
            outputTokens: outputTokens,
            reasoningTokens: data.ReasoningTokens.HasValue ? (long)data.ReasoningTokens.Value : null,
            cacheReadTokens: data.CacheReadTokens.HasValue ? (long)data.CacheReadTokens.Value : null,
            cacheWriteTokens: data.CacheWriteTokens.HasValue ? (long)data.CacheWriteTokens.Value : null,
            nanoAiu: data.Cost,
            estimatedCostUsd: estimatedCostUsd,
            apiCallDurationMs: durationMs,
            initiator: data.Initiator);
#pragma warning restore GHCP001 // Type is for evaluation purposes only and is subject to change or removal in future updates. Suppress this diagnostic to proceed.

        FireAndForgetUsage(usageDataAccess.CreateAsync(record, cancellationToken), logger);
        metrics?.Record(model, AIUsageProvider.CopilotCli, inputTokens, outputTokens, durationMs, estimatedCostUsd);
    }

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
