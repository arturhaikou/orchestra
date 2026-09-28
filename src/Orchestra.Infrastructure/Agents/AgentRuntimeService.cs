using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Orchestra.Application.Agents.Models;
using Orchestra.Application.Agents.Services;
using Orchestra.Application.Agents.Templates;
using Orchestra.Application.Common.Interfaces;
using Orchestra.Application.Jobs.DTOs;
using Orchestra.Application.Jobs.Services;
using Orchestra.Application.Tickets.Common;
using Orchestra.Application.Tickets.DTOs;
using Orchestra.Domain.Entities;
using Orchestra.Domain.Enums;
using Orchestra.Application.Workflows.Interfaces;
using Orchestra.Infrastructure.AiCliIntegrations;

namespace Orchestra.Infrastructure.Agents;

/// <summary>
/// Service for creating and executing AI agents from database Agent entities.
/// </summary>
public class AgentRuntimeService : IAgentRuntimeService
{
    private readonly IChatClientResolver _chatClientResolver;
    private readonly IWorkspaceAIProviderRepository _aiProviderRepository;
    private readonly IAgentDataAccess _agentDataAccess;
    private readonly IJobDataAccess _jobDataAccess;
    private readonly IChatAgentRunner _chatAgentRunner;
    private readonly IToolRetrieverService _toolRetrieverService;
    private readonly IBuiltInAgentTemplateRegistry _templateRegistry;
    private readonly IAiCliClientFactory _cliClientFactory;
    private readonly IJobService _jobService;
    private readonly IJobStepWriter _jobStepWriter;
    private readonly IConversationSnapshotRepository _snapshotRepository;
    private readonly ITicketDataAccess _ticketDataAccess;
    private readonly INotificationService _notificationService;
    private readonly ITicketIdParsingService _ticketIdParsingService;
    private readonly IAgentSkillDataAccess _agentSkillDataAccess;
    private readonly IAgentSkillFolderDataAccess _agentSkillFolderDataAccess;
    private readonly IWorkflowSystemToolRegistry _systemToolRegistry;
    private readonly IJobCancellationRegistry _cancellationRegistry;
    private readonly IAIUsageDataAccess _aiUsageDataAccess;

    // Status GUID from seeding
    private static readonly Guid CompletedStatusId = Guid.Parse("88888888-8888-8888-8888-888888888888");

    public AgentRuntimeService(
        IChatClientResolver chatClientResolver,
        IWorkspaceAIProviderRepository aiProviderRepository,
        IAgentDataAccess agentDataAccess,
        IJobDataAccess jobDataAccess,
        IChatAgentRunner chatAgentRunner,
        IToolRetrieverService toolRetrieverService,
        IBuiltInAgentTemplateRegistry templateRegistry,
        IAiCliClientFactory cliClientFactory,
        IJobService jobService,
        IJobStepWriter jobStepWriter,
        IConversationSnapshotRepository snapshotRepository,
        ITicketDataAccess ticketDataAccess,
        INotificationService notificationService,
        ITicketIdParsingService ticketIdParsingService,
        IAgentSkillDataAccess agentSkillDataAccess,
        IAgentSkillFolderDataAccess agentSkillFolderDataAccess,
        IWorkflowSystemToolRegistry systemToolRegistry,
        IJobCancellationRegistry cancellationRegistry,
        IAIUsageDataAccess aiUsageDataAccess)
    {
        _chatClientResolver = chatClientResolver;
        _aiProviderRepository = aiProviderRepository;
        _agentDataAccess = agentDataAccess;
        _jobDataAccess = jobDataAccess;
        _chatAgentRunner = chatAgentRunner;
        _toolRetrieverService = toolRetrieverService;
        _templateRegistry = templateRegistry;
        _cliClientFactory = cliClientFactory;
        _jobService = jobService;
        _jobStepWriter = jobStepWriter;
        _snapshotRepository = snapshotRepository;
        _ticketDataAccess = ticketDataAccess;
        _notificationService = notificationService;
        _ticketIdParsingService = ticketIdParsingService;
        _agentSkillDataAccess = agentSkillDataAccess;
        _agentSkillFolderDataAccess = agentSkillFolderDataAccess;
        _systemToolRegistry = systemToolRegistry;
        _cancellationRegistry = cancellationRegistry;
        _aiUsageDataAccess = aiUsageDataAccess;
    }

    /// <inheritdoc/>
    public async Task<(string ResponseText, Guid? JobId)> ExecuteAgentAsync(
        Guid agentId,
        AgentContextInput contextInput,
        string? agentModel = null,
        string? projectPrinciples = null,
        string? reasoningEffort = null,
        JobContext? jobContext = null,
        Func<Guid, Task>? onJobCreated = null,
        CancellationToken cancellationToken = default)
    {
        var agentEntity = await _agentDataAccess.GetByIdAsync(agentId, cancellationToken);
        if (agentEntity == null)
            throw new InvalidOperationException($"Agent {agentId} not found");

        Guid? jobId = null;
        if (jobContext is not null)
        {
            jobId = await CreateAndStartJobAsync(jobContext, cancellationToken);
            if (onJobCreated != null && jobId.HasValue)
                await onJobCreated(jobId.Value);
        }

        using var userCts = new CancellationTokenSource();
        using var combinedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, userCts.Token);

        if (jobId.HasValue)
            _cancellationRegistry.Register(jobId.Value, userCts);

        combinedCts.Token.ThrowIfCancellationRequested();

        try
        {
            string result;
            JobTrackingContext? jobTracking = null;

            var effectiveModel = agentModel ?? agentEntity.Model;
            var effectiveReasoningEffort = reasoningEffort ?? agentEntity.ReasoningEffort;

            if (IsCliAgent(agentEntity))
                result = await ExecuteCliAgentAsync(agentEntity, effectiveModel, effectiveReasoningEffort, contextInput.TextPrompt, jobId, jobContext?.WorkspaceId, combinedCts.Token);
            else
            {
                jobTracking = jobId.HasValue && jobContext?.WorkspaceId is not null
                    ? new JobTrackingContext(_jobStepWriter, jobId.Value, jobContext.WorkspaceId, jobContext.WorkflowExecutionId, combinedCts.Token)
                    : null;

                result = await ExecuteChatAgentAsync(
                    agentEntity,
                    agentId,
                    effectiveModel,
                    projectPrinciples,
                    contextInput.TextPrompt,
                    contextInput.Images,
                    jobTracking,
                    jobContext?.WorkflowSystemTools,
                    combinedCts.Token);
            }

            if (jobId.HasValue && jobContext is not null)
            {
                if (jobTracking?.SuspendedQuestionId is not null)
                    await _jobService.SuspendJobAsync(
                        jobId.Value, jobTracking.SuspendedQuestionId.Value, cancellationToken);
                else
                    await _jobService.UpdateJobStatusAsync(
                        jobId.Value,
                        JobStatus.Completed,
                        finalResponse: result,
                        cancellationToken: cancellationToken);
            }

            return (result, jobId);
        }
        catch (OperationCanceledException) when (jobId.HasValue && userCts.IsCancellationRequested)
        {
            // Job was cancelled by user via CancelJobAsync — already marked Cancelled in DB.
            // Terminal-state guard in UpdateJobStatusAsync prevents double-write.
            return (string.Empty, jobId);
        }
        catch (Exception ex)
        {
            if (jobId.HasValue)
                await _jobService.UpdateJobStatusAsync(
                    jobId.Value,
                    JobStatus.Failed,
                    errorMessage: ex.Message,
                    cancellationToken: CancellationToken.None);
            throw;
        }
        finally
        {
            if (jobId.HasValue)
                _cancellationRegistry.Unregister(jobId.Value);
        }
    }

    private async Task<Guid> CreateAndStartJobAsync(
        JobContext jobContext,
        CancellationToken cancellationToken)
    {
        var jobId = await _jobService.CreateJobAsync(
            new CreateJobRequest(
                jobContext.WorkspaceId,
                jobContext.AgentId,
                jobContext.AgentName,
                jobContext.TriggerType,
                jobContext.InitialPrompt,
                jobContext.TicketId,
                jobContext.TicketTitle,
                jobContext.ParentJobId,
                jobContext.WorkflowExecutionId),
            cancellationToken);

        await _jobService.UpdateJobStatusAsync(
            jobId,
            JobStatus.Running,
            cancellationToken: cancellationToken);

        return jobId;
    }

    private bool IsCliAgent(Orchestra.Domain.Entities.Agent agent)
    {
        if (agent.AiCliIntegrationId.HasValue)
            return true;

        if (agent.TemplateIdentifier is null)
            return false;

        var template = _templateRegistry.GetByIdentifier(agent.TemplateIdentifier);
        return template?.IsCliAgent == true;
    }

    private async Task<string> ExecuteCliAgentAsync(
        Orchestra.Domain.Entities.Agent agent,
        string? model,
        string? reasoningEffort,
        string contextPrompt,
        Guid? jobId,
        Guid? workspaceId,
        CancellationToken cancellationToken)
    {
        if (agent.AiCliIntegrationId is null)
            throw new InvalidOperationException(
                $"CLI agent '{agent.Id}' has no AiCliIntegrationId configured. Re-deploy the template to bind a CLI integration.");

        bool isReadOnly;
        if (agent.TemplateIdentifier is null)
            isReadOnly = false;
        else
        {
            var template = _templateRegistry.GetByIdentifier(agent.TemplateIdentifier);
            isReadOnly = template?.IsReadOnlyCli ?? true;
        }

        if (jobId.HasValue && workspaceId.HasValue)
            return await ExecuteCliAgentWithTrackingAsync(agent, model, reasoningEffort, contextPrompt, isReadOnly, jobId.Value, workspaceId.Value, cancellationToken);

        return await ExecuteCliAgentWithoutTrackingAsync(agent, model, reasoningEffort, contextPrompt, isReadOnly, cancellationToken);
    }

    private async Task<string> ExecuteCliAgentWithTrackingAsync(
        Orchestra.Domain.Entities.Agent agent,
        string? model,
        string? reasoningEffort,
        string contextPrompt,
        bool isReadOnly,
        Guid jobId,
        Guid workspaceId,
        CancellationToken cancellationToken,
        string? existingSessionId = null)
    {
        IAiCliClient client;
        try
        {
            client = isReadOnly
                ? await _cliClientFactory.CreateReadOnlyClientAsync(agent.AiCliIntegrationId!.Value, model, reasoningEffort, cancellationToken)
                : await _cliClientFactory.CreateClientAsync(agent.AiCliIntegrationId!.Value, model, reasoningEffort, cancellationToken);
        }
        catch when (model is not null && !string.Equals(model, agent.Model, StringComparison.OrdinalIgnoreCase))
        {
            client = isReadOnly
                ? await _cliClientFactory.CreateReadOnlyClientAsync(agent.AiCliIntegrationId!.Value, agent.Model, agent.ReasoningEffort, cancellationToken)
                : await _cliClientFactory.CreateClientAsync(agent.AiCliIntegrationId!.Value, agent.Model, agent.ReasoningEffort, cancellationToken);
        }

        await using var _ = client;

        var customTools = (await _toolRetrieverService.GetAgentToolsAsync(
            agent.Id,
            cancellationToken: cancellationToken)).ToList();

        var skillNames = (await _agentSkillDataAccess.GetSkillsByAgentIdAsync(agent.Id, cancellationToken))
            .Select(s => s.Name).ToList();
        var skillDirectories = (await _agentSkillFolderDataAccess.GetFoldersByAgentIdAsync(agent.Id, cancellationToken))
            .Select(f => f.FolderPath).ToList();

        await _jobStepWriter.WriteAsync(jobId, workspaceId, JobStepType.AgentStarted, content: contextPrompt, cancellationToken: cancellationToken);
        try
        {
            var result = await client.RunWithTrackingAsync(
                contextPrompt, agent.CustomInstructions, agent.Name,
                _jobStepWriter, jobId, workspaceId, customTools,
                skillDirectories.Count > 0 ? skillDirectories : null,
                skillNames.Count > 0 ? skillNames : null,
                usageDataAccess: _aiUsageDataAccess,
                agentId: agent.Id,
                existingSessionId: existingSessionId,
                cancellationToken: cancellationToken);

            await PersistCliSessionIdAsync(jobId, result.SessionId, cancellationToken);

            await _jobStepWriter.WriteAsync(jobId, workspaceId, JobStepType.AgentCompleted, content: result.Text, cancellationToken: cancellationToken);
            return result.Text;
        }
        catch (Exception ex)
        {
            await _jobStepWriter.WriteAsync(jobId, workspaceId, JobStepType.AgentFailed, content: ex.Message, isError: true, cancellationToken: cancellationToken);
            throw;
        }
    }

    private async Task PersistCliSessionIdAsync(Guid jobId, string? sessionId, CancellationToken cancellationToken)
    {
        if (sessionId is null)
            return;

        var job = await _jobDataAccess.GetByIdAsync(jobId, cancellationToken);
        if (job is null)
            return;

        job.SetCliSessionId(sessionId);
        await _jobDataAccess.UpdateAsync(job, cancellationToken);
    }

    private async Task<string> ExecuteCliAgentWithoutTrackingAsync(
        Orchestra.Domain.Entities.Agent agent,
        string? model,
        string? reasoningEffort,
        string contextPrompt,
        bool isReadOnly,
        CancellationToken cancellationToken)
    {
        var skillNames = (await _agentSkillDataAccess.GetSkillsByAgentIdAsync(agent.Id, cancellationToken))
            .Select(s => s.Name).ToList();
        var skillDirectories = (await _agentSkillFolderDataAccess.GetFoldersByAgentIdAsync(agent.Id, cancellationToken))
            .Select(f => f.FolderPath).ToList();

        IReadOnlyList<string>? skillNamesArg = skillNames.Count > 0 ? skillNames : null;
        IReadOnlyList<string>? skillDirsArg = skillDirectories.Count > 0 ? skillDirectories : null;

        if (isReadOnly)
        {
            IAiCliClient client;
            try
            {
                client = await _cliClientFactory.CreateReadOnlyClientAsync(
                    agent.AiCliIntegrationId!.Value, model, reasoningEffort, cancellationToken);
            }
            catch when (model is not null && !string.Equals(model, agent.Model, StringComparison.OrdinalIgnoreCase))
            {
                client = await _cliClientFactory.CreateReadOnlyClientAsync(
                    agent.AiCliIntegrationId!.Value, agent.Model, agent.ReasoningEffort, cancellationToken);
            }
            await using (client)
            {
                var aiAgent = client.AsReadOnlyAgent(agent.CustomInstructions, agent.Name, skillDirsArg, skillNamesArg);
                var response = await aiAgent.RunAsync(contextPrompt, cancellationToken: cancellationToken);
                return response.GetFinalText() ?? "Agent completed execution (no response text)";
            }
        }
        else
        {
            IAiCliClient client;
            try
            {
                client = await _cliClientFactory.CreateReadOnlyClientAsync(
                    agent.AiCliIntegrationId!.Value, model, reasoningEffort, cancellationToken);
            }
            catch when (model is not null && !string.Equals(model, agent.Model, StringComparison.OrdinalIgnoreCase))
            {
                client = await _cliClientFactory.CreateReadOnlyClientAsync(
                    agent.AiCliIntegrationId!.Value, agent.Model, agent.ReasoningEffort, cancellationToken);
            }
            await using (client)
            {
                var aiAgent = client.AsReadOnlyAgent(agent.CustomInstructions, agent.Name, skillDirsArg, skillNamesArg);
                var response = await aiAgent.RunAsync(contextPrompt, cancellationToken: cancellationToken);
                return response.Text ?? "Agent completed execution (no response text)";
            }
        }
        else
        {
            IAiCliClient client;
            try
            {
                client = await _cliClientFactory.CreateClientAsync(
                    agent.AiCliIntegrationId!.Value, model, reasoningEffort, cancellationToken);
            }
            catch when (model is not null && !string.Equals(model, agent.Model, StringComparison.OrdinalIgnoreCase))
            {
                client = await _cliClientFactory.CreateClientAsync(
                    agent.AiCliIntegrationId!.Value, agent.Model, agent.ReasoningEffort, cancellationToken);
            }
            await using (client)
            {
                var aiAgent = client.AsAgent(agent.CustomInstructions, agent.Name, skillDirsArg, skillNamesArg);
                var response = await aiAgent.RunAsync(contextPrompt, cancellationToken: cancellationToken);
                return response.GetFinalText() ?? "Agent completed execution (no response text)";
            }
        }
    }

    private async Task<string> ExecuteChatAgentAsync(
        Orchestra.Domain.Entities.Agent agentEntity,
        Guid agentId,
        string? agentModel,
        string? projectPrinciples,
        string contextPrompt,
        IReadOnlyList<AgentImageRef> images,
        JobTrackingContext? jobTracking,
        IReadOnlyList<string>? workflowSystemTools,
        CancellationToken cancellationToken)
    {
        var providerConfig = agentEntity.Model is null
            ? await _aiProviderRepository.GetByWorkspaceIdAsync(agentEntity.WorkspaceId, cancellationToken)
            : null;
        var inheritedModel = agentEntity.Model
            ?? providerConfig?.DefaultModelId
            ?? throw new InvalidOperationException(
                $"No model configured for agent {agentEntity.Id} or workspace {agentEntity.WorkspaceId}.");
        IChatClient chatClient;
        try
        {
            chatClient = await _chatClientResolver.ResolveAsync(
                agentEntity.WorkspaceId,
                agentModel ?? inheritedModel,
                cancellationToken);
        }
        catch when (agentModel is not null && !string.Equals(agentModel, inheritedModel, StringComparison.OrdinalIgnoreCase))
        {
            chatClient = await _chatClientResolver.ResolveAsync(
                agentEntity.WorkspaceId,
                inheritedModel,
                cancellationToken);
        }

        var effectiveProjectPrinciples = projectPrinciples ?? agentEntity.ProjectPrinciples;

        if (jobTracking is not null)
        {
            effectiveProjectPrinciples = (effectiveProjectPrinciples ?? "") +
                "\n\nSYSTEM: If any tool returns a string starting with \"WAITING_FOR_USER_INPUT\", " +
                "return that string verbatim and stop calling further tools.";
        }

        var aiFunctions = (await _toolRetrieverService.GetAgentToolsAsync(
            agentId,
            agentModel,
            effectiveProjectPrinciples,
            jobTracking: jobTracking,
            cancellationToken)).ToList();

        if (workflowSystemTools?.Count > 0 && jobTracking is not null)
        {
            foreach (var toolId in workflowSystemTools)
            {
                var fn = _systemToolRegistry.Create(toolId, jobTracking);
                if (fn is not null)
                    aiFunctions.Add(fn);
            }
        }

        var result = await _chatAgentRunner.RunAsync(
            chatClient,
            agentEntity,
            aiFunctions,
            contextPrompt,
            images,
            jobTracking,
            cancellationToken: cancellationToken);

        return result ?? "Agent completed execution (no response text)";
    }

    /// <inheritdoc/>
    public async Task ExecuteRestoredAgentAsync(
        Guid jobId,
        Guid questionId,
        string answersJson,
        CancellationToken cancellationToken = default)
    {
        var job = await _jobDataAccess.GetByIdAsync(jobId, cancellationToken)
            ?? throw new InvalidOperationException($"Job {jobId} not found.");

        if (job.Status is JobStatus.Cancelled or JobStatus.Completed or JobStatus.Failed)
            return;

        var ticketId = job.TicketId;

        var agentEntity = await _agentDataAccess.GetByIdAsync(job.AgentId, cancellationToken)
            ?? throw new InvalidOperationException($"Agent {job.AgentId} not found.");

        var snapshot = await _snapshotRepository.GetByJobAndAgentAsync(jobId, job.AgentId, cancellationToken)
            ?? throw new InvalidOperationException($"No snapshot for job {jobId}.");

        var chatClient = await _chatClientResolver.ResolveAsync(
            agentEntity.WorkspaceId, agentEntity.Model!, cancellationToken);

        var maxSequence = await _jobDataAccess.GetMaxSequenceAsync(jobId, cancellationToken);
        _jobStepWriter.InitializeSequence(maxSequence);

        using var userCts = new CancellationTokenSource();
        using var combinedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, userCts.Token);
        _cancellationRegistry.Register(jobId, userCts);

        combinedCts.Token.ThrowIfCancellationRequested();

        var jobTracking = new JobTrackingContext(_jobStepWriter, jobId, job.WorkspaceId, job.WorkflowExecutionId, combinedCts.Token);

        var aiFunctions = await _toolRetrieverService.GetAgentToolsAsync(
            job.AgentId, agentEntity.Model, agentEntity.ProjectPrinciples,
            jobTracking: jobTracking,
            cancellationToken);

#pragma warning disable MAAI001
        var agent = chatClient
            .AsAIAgent(new ChatClientAgentOptions
            {
                Name = agentEntity.Name,
                ChatOptions = new ChatOptions
                {
                    Instructions = agentEntity.CustomInstructions ?? agentEntity.ProjectPrinciples,
                    Tools = aiFunctions.Cast<AITool>().ToList()
                }
            })
            .AsBuilder()
            .UseOpenTelemetry(sourceName: "Experimental.Microsoft.Agents.AI")
            .Build();

        var session = await agent.DeserializeSessionAsync(
            System.Text.Json.JsonDocument.Parse(snapshot.SerializedSessionJson).RootElement,
            cancellationToken: cancellationToken);
#pragma warning restore MAAI001

        var resumeMessage =
            $"The user has answered the pending question (QuestionId: {questionId}). " +
            $"Answers: {answersJson}. Continue where you left off.";

        await _jobService.UpdateJobStatusAsync(jobId, JobStatus.Running, cancellationToken: cancellationToken);

        try
        {
            var response = await _chatAgentRunner.RunAsync(
                chatClient,
                agentEntity,
                aiFunctions.ToList(),
                resumeMessage,
                null,
                jobTracking,
                session: session,
                cancellationToken: combinedCts.Token);

            if (jobTracking.SuspendedQuestionId is not null)
                await _jobService.SuspendJobAsync(
                    jobId, jobTracking.SuspendedQuestionId.Value, cancellationToken);
            else
            {
                await _jobService.UpdateJobStatusAsync(
                    jobId, JobStatus.Completed, finalResponse: response, cancellationToken: cancellationToken);

                // Update ticket to Completed only for standalone (non-workflow) jobs.
                // Workflow step jobs defer ticket lifecycle to the workflow engine.
                if (ticketId.HasValue && !job.WorkflowExecutionId.HasValue)
                {
                    var ticket = await _ticketDataAccess.GetTicketByIdAsync(ticketId.Value, cancellationToken);
                    if (ticket is not null)
                    {
                        ticket.UpdateStatus(CompletedStatusId);
                        await _ticketDataAccess.UpdateTicketAsync(ticket, cancellationToken);

                        var ticketIdForNotification = BuildCompositeTicketId(ticket);
                        await _notificationService.NotifyTicketStatusChangedAsync(
                            new TicketStatusChangedNotification(
                                ticket.WorkspaceId,
                                ticketIdForNotification,
                                "Completed",
                                "In Progress"),
                            cancellationToken);
                    }
                }
            }
        }
        catch (OperationCanceledException) when (userCts.IsCancellationRequested)
        {
            // Job was cancelled by user — already marked Cancelled in DB via CancelJobAsync.
        }
        catch (Exception ex)
        {
            await _jobService.UpdateJobStatusAsync(
                jobId, JobStatus.Failed, errorMessage: ex.Message, cancellationToken: CancellationToken.None);
            throw;
        }
        finally
        {
            _cancellationRegistry.Unregister(jobId);
        }
    }

    /// <inheritdoc/>
    public async Task ExecuteFollowUpAsync(
        Guid jobId,
        string message,
        bool resumeContext = true,
        CancellationToken cancellationToken = default)
    {
        var job = await _jobDataAccess.GetByIdAsync(jobId, cancellationToken)
            ?? throw new InvalidOperationException($"Job {jobId} not found.");

        if (job.Status is not (JobStatus.Completed or JobStatus.Failed))
            return;

        var agentEntity = await _agentDataAccess.GetByIdAsync(job.AgentId, cancellationToken)
            ?? throw new InvalidOperationException($"Agent {job.AgentId} not found.");

        if (IsCliAgent(agentEntity))
        {
            var canResume = resumeContext && job.CliSessionId is not null;
            var cliPrompt = canResume ? message : BuildFreshContextFollowUpPrompt(job, message);
            var existingSessionId = canResume ? job.CliSessionId : null;

            bool isReadOnly;
            if (agentEntity.TemplateIdentifier is null)
                isReadOnly = false;
            else
            {
                var template = _templateRegistry.GetByIdentifier(agentEntity.TemplateIdentifier);
                isReadOnly = template?.IsReadOnlyCli ?? true;
            }

            var maxSequenceCli = await _jobDataAccess.GetMaxSequenceAsync(jobId, cancellationToken);
            _jobStepWriter.InitializeSequence(maxSequenceCli);

            await _jobService.MarkJobContinuingAsync(jobId, cancellationToken);

            using var userCts = new CancellationTokenSource();
            using var combinedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, userCts.Token);
            _cancellationRegistry.Register(jobId, userCts);

            try
            {
                var result = await ExecuteCliAgentWithTrackingAsync(
                    agentEntity, agentEntity.Model, agentEntity.ReasoningEffort, cliPrompt, isReadOnly,
                    jobId, job.WorkspaceId, combinedCts.Token, existingSessionId);

                await _jobService.UpdateJobStatusAsync(
                    jobId, JobStatus.Completed, finalResponse: result, cancellationToken: cancellationToken);
            }
            catch (OperationCanceledException) when (userCts.IsCancellationRequested) { }
            catch (Exception ex)
            {
                await _jobService.UpdateJobStatusAsync(
                    jobId, JobStatus.Failed, errorMessage: ex.Message, cancellationToken: CancellationToken.None);
                throw;
            }
            finally
            {
                _cancellationRegistry.Unregister(jobId);
            }
        }
        else
        {
            var snapshot = resumeContext
                ? await _snapshotRepository.GetByJobAndAgentAsync(jobId, agentEntity.Id, cancellationToken)
                : null;

            await _jobService.MarkJobContinuingAsync(jobId, cancellationToken);

            var chatClient = await _chatClientResolver.ResolveAsync(
                agentEntity.WorkspaceId, agentEntity.Model!, cancellationToken);

            var maxSequence = await _jobDataAccess.GetMaxSequenceAsync(jobId, cancellationToken);
            _jobStepWriter.InitializeSequence(maxSequence);

            using var userCts = new CancellationTokenSource();
            using var combinedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, userCts.Token);
            _cancellationRegistry.Register(jobId, userCts);

            var jobTracking = new JobTrackingContext(_jobStepWriter, jobId, job.WorkspaceId, job.WorkflowExecutionId, combinedCts.Token);

            var aiFunctions = await _toolRetrieverService.GetAgentToolsAsync(
                job.AgentId, agentEntity.Model, agentEntity.ProjectPrinciples,
                jobTracking: jobTracking,
                cancellationToken);

            object? session = null;
            if (snapshot is not null)
            {
#pragma warning disable MAAI001
                var chatClientForDeserialization = chatClient
                    .AsAIAgent(new ChatClientAgentOptions
                    {
                        Name = agentEntity.Name,
                        ChatOptions = new ChatOptions
                        {
                            Instructions = agentEntity.CustomInstructions ?? agentEntity.ProjectPrinciples,
                            Tools = aiFunctions.Cast<AITool>().ToList()
                        }
                    })
                    .AsBuilder()
                    .UseOpenTelemetry(sourceName: "Experimental.Microsoft.Agents.AI")
                    .Build();

                session = await chatClientForDeserialization.DeserializeSessionAsync(
                    System.Text.Json.JsonDocument.Parse(snapshot.SerializedSessionJson).RootElement,
                    cancellationToken: cancellationToken);
#pragma warning restore MAAI001
            }

            var followUpMessage = session is not null
                ? $"User follow-up: {message}"
                : BuildFreshContextFollowUpPrompt(job, message);

            try
            {
                var response = await _chatAgentRunner.RunAsync(
                    chatClient,
                    agentEntity,
                    aiFunctions.ToList(),
                    followUpMessage,
                    null,
                    jobTracking,
                    session: session,
                    cancellationToken: combinedCts.Token);

                if (jobTracking.SuspendedQuestionId is not null)
                    await _jobService.SuspendJobAsync(
                        jobId, jobTracking.SuspendedQuestionId.Value, cancellationToken);
                else
                    await _jobService.UpdateJobStatusAsync(
                        jobId, JobStatus.Completed, finalResponse: response, cancellationToken: cancellationToken);
            }
            catch (OperationCanceledException) when (userCts.IsCancellationRequested) { }
            catch (Exception ex)
            {
                await _jobService.UpdateJobStatusAsync(
                    jobId, JobStatus.Failed, errorMessage: ex.Message, cancellationToken: CancellationToken.None);
                throw;
            }
            finally
            {
                _cancellationRegistry.Unregister(jobId);
            }
        }
    }

    private static string BuildFreshContextFollowUpPrompt(Orchestra.Domain.Entities.Job job, string message)
    {
        const int maxPromptLength = 2000;
        const int maxResultLength = 4000;

        var initialPrompt = job.InitialPrompt.Length > maxPromptLength
            ? job.InitialPrompt[..maxPromptLength] + "... [truncated]"
            : job.InitialPrompt;

        var previousResult = (job.FinalResponse ?? job.ErrorMessage ?? "(no output)");
        if (previousResult.Length > maxResultLength)
            previousResult = previousResult[..maxResultLength] + "... [truncated]";

        return $"""
            [Original task]
            {initialPrompt}

            [Previous result]
            {previousResult}

            [Follow-up instruction]
            {message}
            """;
    }

    private string BuildCompositeTicketId(Ticket ticket)
    {
        return (ticket.IntegrationId.HasValue && !string.IsNullOrEmpty(ticket.ExternalTicketId))
            ? _ticketIdParsingService.BuildCompositeId(ticket.IntegrationId.Value, ticket.ExternalTicketId)
            : ticket.Id.ToString();
    }
}
