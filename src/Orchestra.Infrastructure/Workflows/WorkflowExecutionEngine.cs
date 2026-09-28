using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using Orchestra.Application.Agents.Models;
using Orchestra.Application.Agents.Services;
using Orchestra.Application.Common.Interfaces;
using Orchestra.Application.Jobs.DTOs;
using Orchestra.Application.Jobs.Services;
using Orchestra.Application.Tickets.Common;
using Orchestra.Application.Tickets.DTOs;
using Orchestra.Application.Workflows.DTOs;
using Orchestra.Application.Workflows.Interfaces;
using Orchestra.Domain.Entities;
using Orchestra.Domain.Enums;
using System.Collections.Generic;

namespace Orchestra.Infrastructure.Workflows;

public class WorkflowExecutionEngine : IWorkflowExecutionEngine
{
    private static readonly Guid NewStatusId = Guid.Parse("55555555-5555-5555-5555-555555555555");
    private static readonly Guid ToDoStatusId = Guid.Parse("66666666-6666-6666-6666-666666666666");
    private static readonly Guid InProgressStatusId = Guid.Parse("77777777-7777-7777-7777-777777777777");
    private static readonly Guid CompletedStatusId = Guid.Parse("88888888-8888-8888-8888-888888888888");
    private readonly IWorkflowExecutionRepository _executionRepository;
    private readonly IWorkflowDefinitionRepository _definitionRepository;
    private readonly IWorkflowApprovalRequestRepository _approvalRequestRepository;
    private readonly IAgentRuntimeService _agentRuntimeService;
    private readonly IAgentDataAccess _agentDataAccess;
    private readonly IAgentContextBuilder _agentContextBuilder;
    private readonly ITicketDataAccess _ticketDataAccess;
    private readonly IJobService _jobService;
    private readonly INotificationService _notificationService;
    private readonly ITicketIdParsingService _ticketIdParsingService;
    private readonly IWorkflowSystemToolRegistry _systemToolRegistry;
    private readonly IWorkspaceAIProviderRepository _aiProviderRepository;
    private readonly IChatClientResolver _chatClientResolver;
    private readonly IJobStepWriter _jobStepWriter;
    private readonly WorkflowApprovalDecisionQueue _approvalDecisionQueue;
    private readonly ILogger<WorkflowExecutionEngine> _logger;

    public WorkflowExecutionEngine(
        IWorkflowExecutionRepository executionRepository,
        IWorkflowDefinitionRepository definitionRepository,
        IWorkflowApprovalRequestRepository approvalRequestRepository,
        IAgentRuntimeService agentRuntimeService,
        IAgentDataAccess agentDataAccess,
        IAgentContextBuilder agentContextBuilder,
        ITicketDataAccess ticketDataAccess,
        IJobService jobService,
        INotificationService notificationService,
        ITicketIdParsingService ticketIdParsingService,
        IWorkflowSystemToolRegistry systemToolRegistry,
        IWorkspaceAIProviderRepository aiProviderRepository,
        IChatClientResolver chatClientResolver,
        IJobStepWriter jobStepWriter,
        WorkflowApprovalDecisionQueue approvalDecisionQueue,
        ILogger<WorkflowExecutionEngine> logger)
    {
        _executionRepository = executionRepository;
        _definitionRepository = definitionRepository;
        _approvalRequestRepository = approvalRequestRepository;
        _agentRuntimeService = agentRuntimeService;
        _agentDataAccess = agentDataAccess;
        _agentContextBuilder = agentContextBuilder;
        _ticketDataAccess = ticketDataAccess;
        _jobService = jobService;
        _notificationService = notificationService;
        _ticketIdParsingService = ticketIdParsingService;
        _systemToolRegistry = systemToolRegistry;
        _aiProviderRepository = aiProviderRepository;
        _chatClientResolver = chatClientResolver;
        _jobStepWriter = jobStepWriter;
        _approvalDecisionQueue = approvalDecisionQueue;
        _logger = logger;
    }

    public async Task<bool> CancelWorkflowAsync(
        Guid workflowExecutionId,
        CancellationToken cancellationToken = default)
    {
        var execution = await _executionRepository.GetByIdAsync(workflowExecutionId, cancellationToken);
        if (execution is null)
            return false;

        if (execution.Status is WorkflowExecutionStatus.Completed or
            WorkflowExecutionStatus.Failed or
            WorkflowExecutionStatus.Cancelled)
            return false;

        var stepExecutions = await _executionRepository.GetStepExecutionsByExecutionIdAsync(
            workflowExecutionId, cancellationToken);

        execution.MarkCancelled();
        await _executionRepository.UpdateAsync(execution, cancellationToken);

        foreach (var stepExecution in stepExecutions)
        {
            if (stepExecution.Status is WorkflowExecutionStatus.Completed or
                WorkflowExecutionStatus.Failed or
                WorkflowExecutionStatus.Cancelled)
                continue;

            stepExecution.MarkCancelled();
            await _executionRepository.UpdateStepExecutionAsync(stepExecution, cancellationToken);
        }

        await _notificationService.NotifyWorkflowExecutionStatusChangedAsync(
            new WorkflowExecutionStatusChangedNotification(
                execution.WorkspaceId,
                execution.Id,
                execution.TicketId,
                WorkflowExecutionStatus.Cancelled),
            cancellationToken);

        if (execution.WorkflowJobId.HasValue)
            await _jobService.CancelJobAsync(execution.WorkflowJobId.Value, cancellationToken);

        return true;
    }

    public async Task StartWorkflowAsync(
        Guid ticketId,
        Guid workflowDefinitionId,
        CancellationToken cancellationToken = default)
    {
        var ticket = await _ticketDataAccess.GetTicketByIdAsync(ticketId, cancellationToken);
        if (ticket is null)
        {
            _logger.LogWarning("Workflow start failed: Ticket {TicketId} not found", ticketId);
            return;
        }

        var steps = await _definitionRepository.GetStepsByDefinitionIdAsync(workflowDefinitionId, cancellationToken);
        if (steps.Count == 0)
        {
            _logger.LogWarning("Workflow {WorkflowId} has no steps; skipping execution", workflowDefinitionId);
            return;
        }

        WorkflowExecution? execution = null;

        try
        {
            execution = WorkflowExecution.Create(workflowDefinitionId, ticketId, ticket.WorkspaceId);
            await _executionRepository.AddAsync(execution, cancellationToken);

            ticket.UpdateStatus(InProgressStatusId);
            await _ticketDataAccess.UpdateTicketAsync(ticket, cancellationToken);

            var ticketIdForNotification = BuildCompositeTicketId(ticket);
            await _notificationService.NotifyTicketStatusChangedAsync(
                new TicketStatusChangedNotification(ticket.WorkspaceId, ticketIdForNotification, "In Progress", "To Do"),
                cancellationToken);

            var workflowDefinition = await _definitionRepository.GetByIdAsync(workflowDefinitionId, cancellationToken);
            var workflowName = workflowDefinition?.Name ?? "Workflow";

            var workflowJobId = await _jobService.CreateWorkflowJobAsync(
                ticket.WorkspaceId,
                workflowName,
                execution.Id,
                ticket.Id,
                ticket.Title,
                cancellationToken);

            execution.AssignWorkflowJob(workflowJobId);
            await _executionRepository.UpdateAsync(execution, cancellationToken);

            await _notificationService.NotifyWorkflowExecutionStatusChangedAsync(
                new WorkflowExecutionStatusChangedNotification(ticket.WorkspaceId, execution.Id, ticketId, WorkflowExecutionStatus.Running),
                cancellationToken);

            await ExecuteStepAsync(execution, steps, stepIndex: 0, previousOutput: null, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Unhandled error starting workflow {WorkflowId} for ticket {TicketId}",
                workflowDefinitionId,
                ticketId);

            if (execution is not null)
                await FailWorkflowAsync(execution, cancellationToken);
        }
    }

    public async Task HandleJobCompletedAsync(
        Guid jobId,
        string? output,
        CancellationToken cancellationToken = default)
    {
        var stepExecution = await _executionRepository.GetStepExecutionByJobIdAsync(jobId, cancellationToken);
        if (stepExecution is null) return;

        stepExecution.MarkCompleted(output);
        await _executionRepository.UpdateStepExecutionAsync(stepExecution, cancellationToken);

        var workflowExecution = await _executionRepository.GetByIdAsync(stepExecution.WorkflowExecutionId, cancellationToken);
        if (workflowExecution is null) return;

        if (workflowExecution.Status == WorkflowExecutionStatus.Cancelled)
            return;

        var steps = await _definitionRepository.GetStepsByDefinitionIdAsync(workflowExecution.WorkflowDefinitionId, cancellationToken);

        await _notificationService.NotifyWorkflowStepCompletedAsync(
            new WorkflowStepCompletedNotification(
                workflowExecution.WorkspaceId,
                workflowExecution.Id,
                workflowExecution.TicketId,
                stepExecution.StepIndex,
                WorkflowExecutionStatus.Completed),
            cancellationToken);

        var currentStep = steps.FirstOrDefault(s => s.Order == stepExecution.StepIndex);
        Guid? nextStepId = currentStep?.TrueNextStepId;

        // Fall back to linear order for Agent steps that have no explicit routing.
        if (nextStepId == null && currentStep?.StepType != WorkflowStepType.Condition)
        {
            var nextStepIndex = stepExecution.StepIndex + 1;
            if (nextStepIndex >= steps.Count)
            {
                await CompleteWorkflowAsync(workflowExecution, cancellationToken);
                return;
            }
            workflowExecution.AdvanceToStep(nextStepIndex);
            await _executionRepository.UpdateAsync(workflowExecution, cancellationToken);
            await ExecuteStepAsync(workflowExecution, steps, nextStepIndex, previousOutput: output, cancellationToken);
            return;
        }

        if (nextStepId == null)
        {
            await CompleteWorkflowAsync(workflowExecution, cancellationToken);
            return;
        }

        var nextStep = steps.FirstOrDefault(s => s.Id == nextStepId.Value);
        if (nextStep == null)
        {
            await CompleteWorkflowAsync(workflowExecution, cancellationToken);
            return;
        }

        workflowExecution.AdvanceToStep(nextStep.Order);
        await _executionRepository.UpdateAsync(workflowExecution, cancellationToken);

        await ExecuteStepAsync(workflowExecution, steps, nextStep.Order, previousOutput: output, cancellationToken);
    }

    public async Task HandleJobWaitingForInputAsync(
        Guid jobId,
        CancellationToken cancellationToken = default)
    {
        var stepExecution = await _executionRepository.GetStepExecutionByJobIdAsync(jobId, cancellationToken);
        if (stepExecution is null) return;

        stepExecution.MarkWaitingForInput();
        await _executionRepository.UpdateStepExecutionAsync(stepExecution, cancellationToken);

        var workflowExecution = await _executionRepository.GetByIdAsync(stepExecution.WorkflowExecutionId, cancellationToken);
        if (workflowExecution is null) return;

        if (workflowExecution.Status == WorkflowExecutionStatus.Cancelled)
            return;

        workflowExecution.MarkWaitingForInput();
        await _executionRepository.UpdateAsync(workflowExecution, cancellationToken);

        if (workflowExecution.WorkflowJobId.HasValue)
            await _jobService.UpdateJobStatusAsync(
                workflowExecution.WorkflowJobId.Value,
                JobStatus.WaitingForInput,
                cancellationToken: cancellationToken);

        await _notificationService.NotifyWorkflowExecutionStatusChangedAsync(
            new WorkflowExecutionStatusChangedNotification(
                workflowExecution.WorkspaceId,
                workflowExecution.Id,
                workflowExecution.TicketId,
                WorkflowExecutionStatus.WaitingForInput),
            cancellationToken);
    }

    public async Task HandleJobResumedAsync(
        Guid jobId,
        CancellationToken cancellationToken = default)
    {
        var stepExecution = await _executionRepository.GetStepExecutionByJobIdAsync(jobId, cancellationToken);
        if (stepExecution is null) return;

        var workflowExecution = await _executionRepository.GetByIdAsync(stepExecution.WorkflowExecutionId, cancellationToken);
        if (workflowExecution is null) return;

        if (workflowExecution.Status == WorkflowExecutionStatus.Cancelled)
            return;

        workflowExecution.AdvanceToStep(workflowExecution.CurrentStepIndex);
        await _executionRepository.UpdateAsync(workflowExecution, cancellationToken);

        if (workflowExecution.WorkflowJobId.HasValue)
            await _jobService.UpdateJobStatusAsync(
                workflowExecution.WorkflowJobId.Value,
                JobStatus.Running,
                cancellationToken: cancellationToken);

        await _notificationService.NotifyWorkflowExecutionStatusChangedAsync(
            new WorkflowExecutionStatusChangedNotification(
                workflowExecution.WorkspaceId,
                workflowExecution.Id,
                workflowExecution.TicketId,
                WorkflowExecutionStatus.Running),
            cancellationToken);
    }

    private async Task ExecuteStepAsync(
        WorkflowExecution workflowExecution,
        List<WorkflowStep> steps,
        int stepIndex,
        string? previousOutput,
        CancellationToken cancellationToken)
    {
        var step = steps.FirstOrDefault(s => s.Order == stepIndex) ?? steps[stepIndex];

        // Human approval steps pause for user decision.
        if (step.StepType == WorkflowStepType.HumanApproval)
        {
            await ExecuteHumanApprovalStepAsync(workflowExecution, steps, step, previousOutput, cancellationToken);
            return;
        }

        // Condition steps are evaluated inline — no agent job needed.
        if (step.StepType == WorkflowStepType.Condition)
        {
            await ExecuteConditionStepAsync(workflowExecution, steps, step, previousOutput, cancellationToken);
            return;
        }

        if (!step.AgentId.HasValue)
        {
            _logger.LogError(
                "Agent step {StepIndex} has no AgentId; failing workflow {ExecutionId}",
                stepIndex, workflowExecution.Id);
            await FailWorkflowAsync(workflowExecution, cancellationToken);
            return;
        }

        var agent = await _agentDataAccess.GetByIdAsync(step.AgentId.Value, cancellationToken);
        if (agent is null)
        {
            _logger.LogError(
                "Agent {AgentId} for workflow step {StepIndex} not found; failing workflow {ExecutionId}",
                step.AgentId.Value, stepIndex, workflowExecution.Id);

            await FailWorkflowAsync(workflowExecution, cancellationToken);
            return;
        }

        var effectiveTicketId = workflowExecution.ActiveTicketId ?? workflowExecution.TicketId;
        var ticket = await _ticketDataAccess.GetTicketByIdAsync(effectiveTicketId, cancellationToken);
        if (ticket is null)
        {
            await FailWorkflowAsync(workflowExecution, cancellationToken);
            return;
        }

        var stepToolsMap = await _definitionRepository.GetSystemToolsByDefinitionIdAsync(
            workflowExecution.WorkflowDefinitionId, cancellationToken);
        var stepTools = stepToolsMap.GetValueOrDefault(step.Id, []);

        var stepExecution = WorkflowStepExecution.Create(workflowExecution.Id, stepIndex);
        await _executionRepository.AddStepExecutionAsync(stepExecution, cancellationToken);

        await _notificationService.NotifyWorkflowStepStartedAsync(
            new WorkflowStepStartedNotification(
                workflowExecution.WorkspaceId,
                workflowExecution.Id,
                workflowExecution.TicketId,
                stepIndex),
            cancellationToken);

        string? responseText = null;
        Guid? jobId = null;
        var stepFailed = false;

        try
        {
            var contextInput = await BuildStepContextAsync(
                ticket, agent, step, stepTools, previousOutput, cancellationToken);

            var jobContext = new JobContext(
                WorkspaceId: workflowExecution.WorkspaceId,
                AgentId: agent.Id,
                AgentName: agent.Name,
                TriggerType: JobTriggerType.Ticket,
                InitialPrompt: contextInput.TextPrompt,
                TicketId: ticket.Id,
                TicketTitle: ticket.Title,
                ParentJobId: workflowExecution.WorkflowJobId,
                WorkflowExecutionId: workflowExecution.Id,
                WorkflowSystemTools: stepTools);

            var (text, createdJobId) = await _agentRuntimeService.ExecuteAgentAsync(
                agent.Id,
                contextInput,
                step.ModelOverride ?? agent.Model,
                agent.ProjectPrinciples,
                step.ReasoningEffortOverride ?? agent.ReasoningEffort,
                jobContext,
                onJobCreated: async id =>
                {
                    stepExecution.AssignJob(id);
                    await _executionRepository.UpdateStepExecutionAsync(stepExecution, cancellationToken);
                    await _notificationService.NotifyWorkflowStepJobAssignedAsync(
                        new WorkflowStepJobAssignedNotification(
                            workflowExecution.WorkspaceId,
                            workflowExecution.Id,
                            workflowExecution.TicketId,
                            stepIndex,
                            id),
                        cancellationToken);
                },
                cancellationToken);

            responseText = text;
            jobId = createdJobId;
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Step {StepIndex} of workflow execution {ExecutionId} failed",
                stepIndex,
                workflowExecution.Id);

            stepExecution.MarkFailed();
            await _executionRepository.UpdateStepExecutionAsync(stepExecution, cancellationToken);

            stepFailed = true;
            await FailWorkflowAsync(workflowExecution, cancellationToken);
        }

        if (!stepFailed && jobId.HasValue)
        {
            var finishedJob = await _jobService.GetJobAsync(jobId.Value, cancellationToken);
            if (finishedJob?.Status == JobStatus.Cancelled)
                return; // workflow was cancelled — stop the step chain
            else if (finishedJob?.Status == JobStatus.WaitingForInput)
                await HandleJobWaitingForInputAsync(jobId.Value, cancellationToken);
            else
                await HandleJobCompletedAsync(jobId.Value, responseText, cancellationToken);
        }
    }

    private async Task ExecuteConditionStepAsync(
        WorkflowExecution workflowExecution,
        List<WorkflowStep> steps,
        WorkflowStep step,
        string? previousOutput,
        CancellationToken cancellationToken)
    {
        _logger.LogInformation(
            "Evaluating condition step {StepId} in workflow execution {ExecutionId}",
            step.Id, workflowExecution.Id);

        var stepExecution = WorkflowStepExecution.Create(workflowExecution.Id, step.Order);
        await _executionRepository.AddStepExecutionAsync(stepExecution, cancellationToken);

        await _notificationService.NotifyWorkflowStepStartedAsync(
            new WorkflowStepStartedNotification(
                workflowExecution.WorkspaceId,
                workflowExecution.Id,
                workflowExecution.TicketId,
                step.Order),
            cancellationToken);

        var conditionJobId = await _jobService.CreateJobAsync(
            new CreateJobRequest(
                WorkspaceId: workflowExecution.WorkspaceId,
                AgentId: Guid.Empty,
                AgentName: "Condition",
                TriggerType: JobTriggerType.Ticket,
                InitialPrompt: step.Condition ?? string.Empty,
                TicketId: workflowExecution.TicketId,
                ParentJobId: workflowExecution.WorkflowJobId,
                WorkflowExecutionId: workflowExecution.Id),
            cancellationToken);

        stepExecution.AssignJob(conditionJobId);
        await _executionRepository.UpdateStepExecutionAsync(stepExecution, cancellationToken);

        await _notificationService.NotifyWorkflowStepJobAssignedAsync(
            new WorkflowStepJobAssignedNotification(
                workflowExecution.WorkspaceId,
                workflowExecution.Id,
                workflowExecution.TicketId,
                step.Order,
                conditionJobId),
            cancellationToken);

        var inputContent = string.IsNullOrWhiteSpace(previousOutput)
            ? $"Condition: {step.Condition}"
            : $"Condition: {step.Condition}\n\nContext (previous step output):\n{previousOutput}";

        await _jobStepWriter.WriteAsync(
            conditionJobId,
            workflowExecution.WorkspaceId,
            JobStepType.ConditionInputContext,
            content: inputContent,
            cancellationToken: cancellationToken);

        bool conditionResult;
        string reasoningText;
        try
        {
            (conditionResult, reasoningText) = await EvaluateConditionAsync(
                workflowExecution.WorkspaceId,
                step.Condition ?? string.Empty,
                previousOutput,
                step.ModelOverride,
                cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Condition evaluation failed for step {StepId}", step.Id);

            await _jobStepWriter.WriteAsync(
                conditionJobId,
                workflowExecution.WorkspaceId,
                JobStepType.ConditionEvaluated,
                content: ex.Message,
                isError: true,
                cancellationToken: CancellationToken.None);

            await _jobService.UpdateJobStatusAsync(
                conditionJobId,
                JobStatus.Failed,
                errorMessage: ex.Message,
                cancellationToken: CancellationToken.None);

            stepExecution.MarkFailed();
            await _executionRepository.UpdateStepExecutionAsync(stepExecution, cancellationToken);
            await FailWorkflowAsync(workflowExecution, cancellationToken);
            return;
        }

        await _jobStepWriter.WriteAsync(
            conditionJobId,
            workflowExecution.WorkspaceId,
            JobStepType.ConditionEvaluated,
            content: reasoningText,
            cancellationToken: cancellationToken);

        var branchResult = conditionResult ? "true" : "false";

        await _jobService.UpdateJobStatusAsync(
            conditionJobId,
            JobStatus.Completed,
            finalResponse: branchResult,
            cancellationToken: cancellationToken);

        stepExecution.MarkCompleted(branchResult);
        await _executionRepository.UpdateStepExecutionAsync(stepExecution, cancellationToken);

        await _notificationService.NotifyWorkflowStepCompletedAsync(
            new WorkflowStepCompletedNotification(
                workflowExecution.WorkspaceId,
                workflowExecution.Id,
                workflowExecution.TicketId,
                step.Order,
                WorkflowExecutionStatus.Completed),
            cancellationToken);

        var nextStepId = conditionResult ? step.TrueNextStepId : step.FalseNextStepId;
        if (nextStepId == null)
        {
            await CompleteWorkflowAsync(workflowExecution, cancellationToken);
            return;
        }

        var nextStep = steps.FirstOrDefault(s => s.Id == nextStepId.Value);
        if (nextStep == null)
        {
            await CompleteWorkflowAsync(workflowExecution, cancellationToken);
            return;
        }

        workflowExecution.AdvanceToStep(nextStep.Order);
        await _executionRepository.UpdateAsync(workflowExecution, cancellationToken);

        // Detect loopback: step already has a job execution in this workflow run
        var allExecutions = await _executionRepository.GetStepExecutionsByExecutionIdAsync(workflowExecution.Id, cancellationToken);
        var existingExecution = allExecutions
            .Where(e => e.StepIndex == nextStep.Order && e.JobId.HasValue)
            .OrderByDescending(e => e.StartedAt)
            .ThenByDescending(e => e.Id)
            .FirstOrDefault();

        if (existingExecution != null)
        {
            // Loopback path: check retry limit before proceeding
            if (step.MaxRetries.HasValue && existingExecution.RetryCount >= step.MaxRetries.Value)
            {
                _logger.LogWarning(
                    "Maximum retries ({MaxRetries}) reached for step {StepOrder} in workflow execution {ExecutionId}",
                    step.MaxRetries.Value, nextStep.Order, workflowExecution.Id);
                await FailWorkflowAsync(workflowExecution, cancellationToken);
                return;
            }

            existingExecution.MarkRunning();
            await _executionRepository.UpdateStepExecutionAsync(existingExecution, cancellationToken);
            await _notificationService.NotifyWorkflowStepStartedAsync(
                new WorkflowStepStartedNotification(
                    workflowExecution.WorkspaceId,
                    workflowExecution.Id,
                    workflowExecution.TicketId,
                    nextStep.Order),
                cancellationToken);
            await _notificationService.NotifyWorkflowStepJobAssignedAsync(
                new WorkflowStepJobAssignedNotification(
                    workflowExecution.WorkspaceId,
                    workflowExecution.Id,
                    workflowExecution.TicketId,
                    nextStep.Order,
                    existingExecution.JobId!.Value),
                cancellationToken);

            // Continue the existing job via follow-up (resumes the prior conversation unless the
            // step author opted into a fresh-context retry)
            try
            {
                await _agentRuntimeService.ExecuteFollowUpAsync(
                    existingExecution.JobId!.Value,
                    previousOutput ?? string.Empty,
                    resumeContext: !step.ForceFreshContextOnRetry,
                    cancellationToken: cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                await MarkRetryFailedAsync(workflowExecution, existingExecution, nextStep.Order);
                throw;
            }

            var retriedJob = await _jobService.GetJobAsync(existingExecution.JobId.Value, cancellationToken);
            var retriedOutput = retriedJob?.FinalResponse;

            existingExecution.IncrementRetry();
            existingExecution.MarkCompleted(retriedOutput);
            await _executionRepository.UpdateStepExecutionAsync(existingExecution, cancellationToken);

            await _notificationService.NotifyWorkflowStepCompletedAsync(
                new WorkflowStepCompletedNotification(
                    workflowExecution.WorkspaceId,
                    workflowExecution.Id,
                    workflowExecution.TicketId,
                    nextStep.Order,
                    WorkflowExecutionStatus.Completed),
                cancellationToken);

            // Advance to the step after the retried step, using the same routing logic as HandleJobCompletedAsync
            Guid? afterRetryStepId = nextStep.TrueNextStepId;
            if (afterRetryStepId == null && nextStep.StepType != WorkflowStepType.Condition)
            {
                var afterRetryIndex = nextStep.Order + 1;
                if (afterRetryIndex >= steps.Count)
                {
                    await CompleteWorkflowAsync(workflowExecution, cancellationToken);
                    return;
                }
                workflowExecution.AdvanceToStep(afterRetryIndex);
                await _executionRepository.UpdateAsync(workflowExecution, cancellationToken);
                await ExecuteStepAsync(workflowExecution, steps, afterRetryIndex, retriedOutput, cancellationToken);
                return;
            }

            if (afterRetryStepId == null)
            {
                await CompleteWorkflowAsync(workflowExecution, cancellationToken);
                return;
            }

            var afterRetryStep = steps.FirstOrDefault(s => s.Id == afterRetryStepId.Value);
            if (afterRetryStep == null)
            {
                await CompleteWorkflowAsync(workflowExecution, cancellationToken);
                return;
            }

            workflowExecution.AdvanceToStep(afterRetryStep.Order);
            await _executionRepository.UpdateAsync(workflowExecution, cancellationToken);
            await ExecuteStepAsync(workflowExecution, steps, afterRetryStep.Order, retriedOutput, cancellationToken);
        }
        else
        {
            // Forward path: first-time execution of this step
            await ExecuteStepAsync(workflowExecution, steps, nextStep.Order, previousOutput, cancellationToken);
        }
    }

    private async Task ExecuteHumanApprovalStepAsync(
        WorkflowExecution workflowExecution,
        List<WorkflowStep> steps,
        WorkflowStep step,
        string? previousOutput,
        CancellationToken cancellationToken)
    {
        _logger.LogInformation(
            "Executing human approval step {StepId} in workflow execution {ExecutionId}",
            step.Id, workflowExecution.Id);

        var stepExecution = WorkflowStepExecution.Create(workflowExecution.Id, step.Order);
        await _executionRepository.AddStepExecutionAsync(stepExecution, cancellationToken);

        await _notificationService.NotifyWorkflowStepStartedAsync(
            new WorkflowStepStartedNotification(
                workflowExecution.WorkspaceId,
                workflowExecution.Id,
                workflowExecution.TicketId,
                step.Order),
            cancellationToken);

        var approvalRequest = WorkflowApprovalRequest.Create(
            workflowExecution.Id,
            stepExecution.Id,
            workflowExecution.WorkspaceId,
            previousOutput);

        await _approvalRequestRepository.AddAsync(approvalRequest, cancellationToken);

        workflowExecution.MarkWaitingForInput();
        await _executionRepository.UpdateAsync(workflowExecution, cancellationToken);

        stepExecution.MarkWaitingForInput();
        await _executionRepository.UpdateStepExecutionAsync(stepExecution, cancellationToken);

        if (workflowExecution.WorkflowJobId.HasValue)
            await _jobService.UpdateJobStatusAsync(
                workflowExecution.WorkflowJobId.Value,
                JobStatus.WaitingForInput,
                cancellationToken: cancellationToken);

        await _notificationService.NotifyWorkflowExecutionStatusChangedAsync(
            new WorkflowExecutionStatusChangedNotification(
                workflowExecution.WorkspaceId,
                workflowExecution.Id,
                workflowExecution.TicketId,
                WorkflowExecutionStatus.WaitingForInput),
            cancellationToken);

        await _notificationService.NotifyWorkflowApprovalRequestedAsync(
            new WorkflowApprovalRequestedNotification(
                workflowExecution.WorkspaceId,
                workflowExecution.Id,
                workflowExecution.TicketId,
                step.Order,
                approvalRequest.Id),
            cancellationToken);

        var ticket = await _ticketDataAccess.GetTicketByIdAsync(workflowExecution.TicketId, cancellationToken);
        if (ticket != null)
        {
            var previousStep = steps.Where(s => s.Order < step.Order).OrderByDescending(s => s.Order).FirstOrDefault();
            var previousStepName = previousStep?.StepType == WorkflowStepType.Agent ? "Agent" : "Previous Step";

            await _notificationService.NotifyGlobalWorkflowApprovalRequestedAsync(
                new GlobalWorkflowApprovalRequestedNotification(
                    workflowExecution.WorkspaceId,
                    ticket.WorkspaceId,
                    workflowExecution.Id,
                    workflowExecution.TicketId,
                    ticket.Title,
                    previousStepName,
                    previousOutput,
                    approvalRequest.Id),
                cancellationToken);
        }
    }

    public async Task<bool> HandleApprovalDecisionAsync(
        Guid approvalRequestId,
        ApprovalDecision decision,
        CancellationToken cancellationToken = default,
        string? humanNotes = null)
    {
        var approvalRequest = await _approvalRequestRepository.GetByIdAsync(approvalRequestId, cancellationToken);
        if (approvalRequest is null)
        {
            throw new InvalidOperationException($"Approval request {approvalRequestId} was not found.");
        }

        if (approvalRequest.Status != ApprovalStatus.Pending)
        {
            return false;
        }

        if (decision == ApprovalDecision.Cancel)
        {
            approvalRequest.Cancel();
            await _approvalRequestRepository.UpdateAsync(approvalRequest, cancellationToken);
            await CancelWorkflowAsync(approvalRequest.WorkflowExecutionId, cancellationToken);
            return true;
        }

        var stepExecution = await _executionRepository.GetStepExecutionByIdAsync(
            approvalRequest.StepExecutionId, cancellationToken)
            ?? throw new InvalidOperationException($"Step execution {approvalRequest.StepExecutionId} was not found.");
        var workflowExecution = await _executionRepository.GetByIdAsync(
            approvalRequest.WorkflowExecutionId, cancellationToken)
            ?? throw new InvalidOperationException($"Workflow execution {approvalRequest.WorkflowExecutionId} was not found.");

        if (decision == ApprovalDecision.Approve)
            approvalRequest.Approve(humanNotes);
        else
            approvalRequest.Reject(humanNotes);
        await _approvalRequestRepository.UpdateAsync(approvalRequest, cancellationToken);

        stepExecution.MarkCompleted(approvalRequest.PreviousStepOutput ?? string.Empty);
        await _executionRepository.UpdateStepExecutionAsync(stepExecution, cancellationToken);

        workflowExecution.AdvanceToStep(stepExecution.StepIndex);
        await _executionRepository.UpdateAsync(workflowExecution, cancellationToken);

        if (workflowExecution.WorkflowJobId.HasValue)
            await _jobService.UpdateJobStatusAsync(
                workflowExecution.WorkflowJobId.Value,
                JobStatus.Running,
                cancellationToken: cancellationToken);

        await _notificationService.NotifyWorkflowStepCompletedAsync(
            new WorkflowStepCompletedNotification(
                workflowExecution.WorkspaceId,
                workflowExecution.Id,
                workflowExecution.TicketId,
                stepExecution.StepIndex,
                WorkflowExecutionStatus.Completed),
            cancellationToken);
        await _notificationService.NotifyWorkflowExecutionStatusChangedAsync(
            new WorkflowExecutionStatusChangedNotification(
                workflowExecution.WorkspaceId,
                workflowExecution.Id,
                workflowExecution.TicketId,
                WorkflowExecutionStatus.Running),
            cancellationToken);

        await _approvalDecisionQueue.EnqueueAsync(
            new WorkflowApprovalDecision(approvalRequestId, decision, approvalRequest.HumanNotes),
            CancellationToken.None);
        return true;
    }

    public async Task ContinueApprovalDecisionAsync(
        Guid approvalRequestId,
        ApprovalDecision decision,
        CancellationToken cancellationToken = default,
        string? humanNotes = null)
    {
        var approvalRequest = await _approvalRequestRepository.GetByIdAsync(approvalRequestId, cancellationToken);
        if (approvalRequest is null)
            throw new InvalidOperationException($"Approval request {approvalRequestId} was not found.");

        var expectedStatus = decision switch
        {
            ApprovalDecision.Approve => ApprovalStatus.Approved,
            ApprovalDecision.Reject => ApprovalStatus.Rejected,
            _ => throw new InvalidOperationException($"Decision {decision} cannot be continued.")
        };
        if (approvalRequest.Status != expectedStatus)
            throw new InvalidOperationException($"Approval request {approvalRequestId} is not {expectedStatus}.");

        var stepExecution = await _executionRepository.GetStepExecutionByIdAsync(
            approvalRequest.StepExecutionId, cancellationToken)
            ?? throw new InvalidOperationException($"Step execution {approvalRequest.StepExecutionId} was not found.");
        var workflowExecution = await _executionRepository.GetByIdAsync(
            approvalRequest.WorkflowExecutionId, cancellationToken)
            ?? throw new InvalidOperationException($"Workflow execution {approvalRequest.WorkflowExecutionId} was not found.");
        var steps = await _definitionRepository.GetStepsByDefinitionIdAsync(
            workflowExecution.WorkflowDefinitionId, cancellationToken);
        var currentStep = steps.FirstOrDefault(s => s.Order == stepExecution.StepIndex)
            ?? throw new InvalidOperationException($"Workflow step {stepExecution.StepIndex} was not found.");

        try
        {
            if (decision == ApprovalDecision.Approve)
                await HandleApprovalApprovedAsync(
                    approvalRequest, stepExecution, workflowExecution, steps, currentStep, humanNotes, cancellationToken);
            else
                await HandleApprovalRejectedAsync(
                    approvalRequest, stepExecution, workflowExecution, steps, currentStep, humanNotes, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to continue workflow execution {ExecutionId} after approval {ApprovalRequestId}",
                workflowExecution.Id,
                approvalRequestId);
            await FailWorkflowAsync(workflowExecution, CancellationToken.None);
            throw;
        }
    }

    private async Task HandleApprovalApprovedAsync(
        WorkflowApprovalRequest approvalRequest,
        WorkflowStepExecution stepExecution,
        WorkflowExecution workflowExecution,
        List<WorkflowStep> steps,
        WorkflowStep currentStep,
        string? humanNotes,
        CancellationToken cancellationToken)
    {
        Guid? nextStepId = currentStep.TrueNextStepId;

        // Fall back to linear order if no explicit routing.
        if (nextStepId == null)
        {
            var nextStepIndex = stepExecution.StepIndex + 1;
            if (nextStepIndex >= steps.Count)
            {
                await CompleteWorkflowAsync(workflowExecution, cancellationToken);
                return;
            }
            workflowExecution.AdvanceToStep(nextStepIndex);
            await _executionRepository.UpdateAsync(workflowExecution, cancellationToken);
            await ExecuteStepAsync(workflowExecution, steps, nextStepIndex, AppendHumanNotes(approvalRequest.PreviousStepOutput, humanNotes), cancellationToken);
            return;
        }

        var nextStep = steps.FirstOrDefault(s => s.Id == nextStepId.Value);
        if (nextStep == null)
        {
            await CompleteWorkflowAsync(workflowExecution, cancellationToken);
            return;
        }

        workflowExecution.AdvanceToStep(nextStep.Order);
        await _executionRepository.UpdateAsync(workflowExecution, cancellationToken);
        await ExecuteStepAsync(workflowExecution, steps, nextStep.Order, AppendHumanNotes(approvalRequest.PreviousStepOutput, humanNotes), cancellationToken);
    }

    private async Task HandleApprovalRejectedAsync(
        WorkflowApprovalRequest approvalRequest,
        WorkflowStepExecution stepExecution,
        WorkflowExecution workflowExecution,
        List<WorkflowStep> steps,
        WorkflowStep currentStep,
        string? humanNotes,
        CancellationToken cancellationToken)
    {
        var nextStepId = currentStep.FalseNextStepId;
        if (nextStepId == null)
        {
            _logger.LogWarning(
                "Approval step {StepId} rejected but no FalseNextStepId configured; failing workflow {ExecutionId}",
                currentStep.Id, workflowExecution.Id);
            await FailWorkflowAsync(workflowExecution, cancellationToken);
            return;
        }

        var nextStep = steps.FirstOrDefault(s => s.Id == nextStepId.Value);
        if (nextStep == null)
        {
            await FailWorkflowAsync(workflowExecution, cancellationToken);
            return;
        }

        workflowExecution.AdvanceToStep(nextStep.Order);
        await _executionRepository.UpdateAsync(workflowExecution, cancellationToken);

        // Detect loopback: step already has execution in this workflow run
        var allExecutions = await _executionRepository.GetStepExecutionsByExecutionIdAsync(workflowExecution.Id, cancellationToken);
        var existingExecution = allExecutions
            .Where(e => e.StepIndex == nextStep.Order && e.JobId.HasValue)
            .OrderByDescending(e => e.StartedAt)
            .ThenByDescending(e => e.Id)
            .FirstOrDefault();

        if (existingExecution != null)
        {
            // Loopback path: check retry limit before proceeding
            if (currentStep.MaxRetries.HasValue && existingExecution.RetryCount >= currentStep.MaxRetries.Value)
            {
                _logger.LogWarning(
                    "Maximum retries ({MaxRetries}) reached for loopback in workflow execution {ExecutionId}",
                    currentStep.MaxRetries.Value, workflowExecution.Id);
                await FailWorkflowAsync(workflowExecution, cancellationToken);
                return;
            }

            existingExecution.MarkRunning();
            await _executionRepository.UpdateStepExecutionAsync(existingExecution, cancellationToken);
            await _notificationService.NotifyWorkflowStepStartedAsync(
                new WorkflowStepStartedNotification(
                    workflowExecution.WorkspaceId,
                    workflowExecution.Id,
                    workflowExecution.TicketId,
                    nextStep.Order),
                cancellationToken);
            await _notificationService.NotifyWorkflowStepJobAssignedAsync(
                new WorkflowStepJobAssignedNotification(
                    workflowExecution.WorkspaceId,
                    workflowExecution.Id,
                    workflowExecution.TicketId,
                    nextStep.Order,
                    existingExecution.JobId!.Value),
                cancellationToken);

            // Continue the existing job via follow-up
            try
            {
                await _agentRuntimeService.ExecuteFollowUpAsync(
                    existingExecution.JobId!.Value,
                    string.IsNullOrWhiteSpace(humanNotes)
                        ? approvalRequest.PreviousStepOutput ?? string.Empty
                        : humanNotes,
                    resumeContext: !currentStep.ForceFreshContextOnRetry,
                    cancellationToken: cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                await MarkRetryFailedAsync(workflowExecution, existingExecution, nextStep.Order);
                throw;
            }

            var retriedJob = await _jobService.GetJobAsync(existingExecution.JobId.Value, cancellationToken);
            var retriedOutput = retriedJob?.FinalResponse;

            existingExecution.IncrementRetry();
            existingExecution.MarkCompleted(retriedOutput);
            await _executionRepository.UpdateStepExecutionAsync(existingExecution, cancellationToken);

            await _notificationService.NotifyWorkflowStepCompletedAsync(
                new WorkflowStepCompletedNotification(
                    workflowExecution.WorkspaceId,
                    workflowExecution.Id,
                    workflowExecution.TicketId,
                    nextStep.Order,
                    WorkflowExecutionStatus.Completed),
                cancellationToken);

            // Advance to the step after the retried step
            Guid? afterRetryStepId = nextStep.TrueNextStepId;
            if (afterRetryStepId == null && nextStep.StepType != WorkflowStepType.Condition && nextStep.StepType != WorkflowStepType.HumanApproval)
            {
                var afterRetryIndex = nextStep.Order + 1;
                if (afterRetryIndex >= steps.Count)
                {
                    await CompleteWorkflowAsync(workflowExecution, cancellationToken);
                    return;
                }
                workflowExecution.AdvanceToStep(afterRetryIndex);
                await _executionRepository.UpdateAsync(workflowExecution, cancellationToken);
                await ExecuteStepAsync(workflowExecution, steps, afterRetryIndex, retriedOutput, cancellationToken);
                return;
            }

            if (afterRetryStepId == null)
            {
                await CompleteWorkflowAsync(workflowExecution, cancellationToken);
                return;
            }

            var afterRetryStep = steps.FirstOrDefault(s => s.Id == afterRetryStepId.Value);
            if (afterRetryStep == null)
            {
                await CompleteWorkflowAsync(workflowExecution, cancellationToken);
                return;
            }

            workflowExecution.AdvanceToStep(afterRetryStep.Order);
            await _executionRepository.UpdateAsync(workflowExecution, cancellationToken);
            await ExecuteStepAsync(workflowExecution, steps, afterRetryStep.Order, retriedOutput, cancellationToken);
        }
        else
        {
            // Forward path: first-time execution of this step
            await ExecuteStepAsync(workflowExecution, steps, nextStep.Order, AppendHumanNotes(approvalRequest.PreviousStepOutput, humanNotes), cancellationToken);
        }
    }

    private async Task MarkRetryFailedAsync(
        WorkflowExecution workflowExecution,
        WorkflowStepExecution stepExecution,
        int stepIndex)
    {
        stepExecution.MarkFailed();
        await _executionRepository.UpdateStepExecutionAsync(stepExecution, CancellationToken.None);
        await _notificationService.NotifyWorkflowStepCompletedAsync(
            new WorkflowStepCompletedNotification(
                workflowExecution.WorkspaceId,
                workflowExecution.Id,
                workflowExecution.TicketId,
                stepIndex,
                WorkflowExecutionStatus.Failed),
            CancellationToken.None);
    }

    private static string? AppendHumanNotes(string? previousOutput, string? humanNotes)
    {
        if (string.IsNullOrWhiteSpace(humanNotes))
            return previousOutput;

        var notesSection = $"## Human Notes\n\n{humanNotes.Trim()}";
        return string.IsNullOrWhiteSpace(previousOutput)
            ? notesSection
            : $"{previousOutput.TrimEnd()}\n\n{notesSection}";
    }

    private async Task<(bool Result, string ReasoningText)> EvaluateConditionAsync(
        Guid workspaceId,
        string condition,
        string? context,
        string? modelOverride,
        CancellationToken cancellationToken)
    {
        var aiConfig = await _aiProviderRepository.GetByWorkspaceIdAsync(workspaceId, cancellationToken);
        var modelId = modelOverride ?? aiConfig?.DefaultModelId
            ?? throw new InvalidOperationException(
                $"No default AI model configured for workspace {workspaceId}. Configure a default model in provider settings.");

        IChatClient chatClient;
        try
        {
            chatClient = await _chatClientResolver.ResolveAsync(workspaceId, modelId, cancellationToken);
        }
        catch when (modelOverride is not null && !string.Equals(modelOverride, aiConfig?.DefaultModelId, StringComparison.OrdinalIgnoreCase))
        {
            chatClient = await _chatClientResolver.ResolveAsync(
                workspaceId,
                aiConfig?.DefaultModelId ?? throw new InvalidOperationException(
                    $"No default AI model configured for workspace {workspaceId}."),
                cancellationToken);
        }

        var prompt = string.IsNullOrWhiteSpace(context)
            ? $"Condition: {condition}\n\nAnswer YES or NO on the first line, then briefly explain your reasoning in 1-2 sentences."
            : $"Previous output:\n{context}\n\nCondition: {condition}\n\nAnswer YES or NO on the first line, then briefly explain your reasoning in 1-2 sentences.";

        var response = await chatClient.GetResponseAsync(
            [new ChatMessage(ChatRole.User, prompt)],
            cancellationToken: cancellationToken);

        var fullText = response.Text ?? string.Empty;
        var firstLine = fullText.Split('\n', 2)[0];
        var result = firstLine.Contains("YES", StringComparison.OrdinalIgnoreCase);

        return (result, fullText);
    }

    private async Task<AgentContextInput> BuildStepContextAsync(
        Ticket ticket,
        Agent agent,
        WorkflowStep step,
        List<string> stepTools,
        string? previousOutput,
        CancellationToken cancellationToken)
    {
        var baseInput = await _agentContextBuilder.BuildAgentContextWithIntegrationsAsync(
            ticket, agent, cancellationToken);

        var text = step.PassPreviousOutput && !string.IsNullOrWhiteSpace(previousOutput)
            ? $"{baseInput.TextPrompt}\n\n[Previous Step Output]\n{previousOutput}"
            : baseInput.TextPrompt;

        text = AppendInstructionOverride(text, step.InstructionOverride);
        text = AppendSystemToolInstructions(text, stepTools);

        return new AgentContextInput(text, baseInput.Images);
    }

    private static string AppendInstructionOverride(string context, string? instructionOverride)
    {
        if (string.IsNullOrWhiteSpace(instructionOverride))
            return context;

        return $"{context}\n\n[Step Instructions]\n{instructionOverride}";
    }

    private static string AppendSystemToolInstructions(string context, List<string> stepTools)
    {
        if (!stepTools.Contains("switch_workflow_ticket"))
            return context;

        return context +
               "\n\n[Workflow Tool Instructions]\n" +
               "If you create an external ticket (Jira issue, GitHub issue, GitLab issue, etc.) during this step, " +
               "you MUST immediately call `switch_workflow_ticket` with the issue key and the integration ID. " +
               "This redirects all subsequent workflow steps to work on the newly created ticket instead of the current one.";
    }

    private async Task CompleteWorkflowAsync(WorkflowExecution workflowExecution, CancellationToken cancellationToken)
    {
        workflowExecution.MarkCompleted();
        await _executionRepository.UpdateAsync(workflowExecution, cancellationToken);

        // Update associated ticket status to Completed (use active ticket if switched)
        await UpdateTicketCompletedAsync(workflowExecution.ActiveTicketId ?? workflowExecution.TicketId, cancellationToken);

        if (workflowExecution.WorkflowJobId.HasValue)
            await _jobService.UpdateJobStatusAsync(
                workflowExecution.WorkflowJobId.Value,
                JobStatus.Completed,
                cancellationToken: cancellationToken);

        await _notificationService.NotifyWorkflowExecutionStatusChangedAsync(
            new WorkflowExecutionStatusChangedNotification(
                workflowExecution.WorkspaceId,
                workflowExecution.Id,
                workflowExecution.TicketId,
                WorkflowExecutionStatus.Completed),
            cancellationToken);

        _logger.LogInformation(
            "Workflow execution {ExecutionId} completed for ticket {TicketId}",
            workflowExecution.Id,
            workflowExecution.TicketId);
    }

    private async Task FailWorkflowAsync(WorkflowExecution workflowExecution, CancellationToken cancellationToken)
    {
        workflowExecution.MarkFailed();
        await _executionRepository.UpdateAsync(workflowExecution, cancellationToken);
        var effectiveTicketId = workflowExecution.ActiveTicketId ?? workflowExecution.TicketId;
        // Update associated ticket status to Completed (use active ticket if switched)
        await UpdateTicketCompletedAsync(effectiveTicketId, cancellationToken);
        if (workflowExecution.WorkflowJobId.HasValue)
            await _jobService.UpdateJobStatusAsync(
                workflowExecution.WorkflowJobId.Value,
                JobStatus.Failed,
                errorMessage: "Workflow execution failed",
                cancellationToken: cancellationToken);

        await _notificationService.NotifyWorkflowExecutionStatusChangedAsync(
            new WorkflowExecutionStatusChangedNotification(
                workflowExecution.WorkspaceId,
                workflowExecution.Id,
                workflowExecution.TicketId,
                WorkflowExecutionStatus.Failed),
            cancellationToken);

        await RevertTicketToDoAsync(effectiveTicketId, cancellationToken);
    }

    private async Task RevertTicketToDoAsync(Guid ticketId, CancellationToken cancellationToken)
    {
        try
        {
            var ticket = await _ticketDataAccess.GetTicketByIdAsync(ticketId, cancellationToken);
            if (ticket is null) return;

            // Set ticket to New status for manual restart instead of automatic retry
            ticket.UpdateStatus(NewStatusId);
            await _ticketDataAccess.UpdateTicketAsync(ticket, cancellationToken);

            var ticketIdForNotification = BuildCompositeTicketId(ticket);
            await _notificationService.NotifyTicketStatusChangedAsync(
                new TicketStatusChangedNotification(ticket.WorkspaceId, ticketIdForNotification, "New", "In Progress"),
                cancellationToken);

            _logger.LogInformation(
                "Ticket {TicketId} set to New status after workflow failure for manual restart",
                ticketId);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to set ticket {TicketId} to New status after workflow failure",
                ticketId);
        }
    }

    private async Task UpdateTicketCompletedAsync(Guid ticketId, CancellationToken cancellationToken)
    {
        try
        {
            var ticket = await _ticketDataAccess.GetTicketByIdAsync(ticketId, cancellationToken);
            if (ticket is null) return;

            ticket.UpdateStatus(CompletedStatusId);
            await _ticketDataAccess.UpdateTicketAsync(ticket, cancellationToken);

            var ticketIdForNotification = BuildCompositeTicketId(ticket);
            await _notificationService.NotifyTicketStatusChangedAsync(
                new TicketStatusChangedNotification(ticket.WorkspaceId, ticketIdForNotification, "Completed", "In Progress"),
                cancellationToken);

            _logger.LogInformation(
                "Ticket {TicketId} updated to Completed after workflow execution",
                ticketId);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to update ticket {TicketId} to Completed status after workflow execution",
                ticketId);
        }
    }

    private string BuildCompositeTicketId(Ticket ticket)
    {
        return (ticket.IntegrationId.HasValue && !string.IsNullOrEmpty(ticket.ExternalTicketId))
            ? _ticketIdParsingService.BuildCompositeId(ticket.IntegrationId.Value, ticket.ExternalTicketId)
            : ticket.Id.ToString();
    }
}
