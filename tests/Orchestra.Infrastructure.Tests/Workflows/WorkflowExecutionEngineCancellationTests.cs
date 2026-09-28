using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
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
using Orchestra.Infrastructure.Workflows;

namespace Orchestra.Infrastructure.Tests.Workflows;

public class WorkflowExecutionEngineCancellationTests
{
    [Fact]
    public async Task CancelWorkflowAsyncCancelsUnfinishedStepAttemptsAndPreservesTerminalAttempts()
    {
        var executionRepository = Substitute.For<IWorkflowExecutionRepository>();
        var jobService = Substitute.For<IJobService>();
        var notificationService = Substitute.For<INotificationService>();
        var engine = new WorkflowExecutionEngine(
            executionRepository,
            Substitute.For<IWorkflowDefinitionRepository>(),
            Substitute.For<IWorkflowApprovalRequestRepository>(),
            Substitute.For<IAgentRuntimeService>(),
            Substitute.For<IAgentDataAccess>(),
            Substitute.For<IAgentContextBuilder>(),
            Substitute.For<ITicketDataAccess>(),
            jobService,
            notificationService,
            Substitute.For<ITicketIdParsingService>(),
            Substitute.For<IWorkflowSystemToolRegistry>(),
            Substitute.For<IWorkspaceAIProviderRepository>(),
            Substitute.For<IChatClientResolver>(),
            Substitute.For<IJobStepWriter>(),
            new WorkflowApprovalDecisionQueue(),
            NullLogger<WorkflowExecutionEngine>.Instance);

        var execution = WorkflowExecution.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var workflowJobId = Guid.NewGuid();
        execution.AssignWorkflowJob(workflowJobId);

        var completedStep = WorkflowStepExecution.Create(execution.Id, 0);
        completedStep.MarkCompleted("done");
        var failedStep = WorkflowStepExecution.Create(execution.Id, 1);
        failedStep.MarkFailed();
        var runningStep = WorkflowStepExecution.Create(execution.Id, 2);
        var waitingStep = WorkflowStepExecution.Create(execution.Id, 3);
        waitingStep.MarkWaitingForInput();
        var cancelledStep = WorkflowStepExecution.Create(execution.Id, 4);
        cancelledStep.MarkCancelled();

        var stepExecutions = new List<WorkflowStepExecution>
        {
            completedStep,
            failedStep,
            runningStep,
            waitingStep,
            cancelledStep,
        };
        executionRepository.GetByIdAsync(execution.Id, Arg.Any<CancellationToken>())
            .Returns(execution);
        executionRepository.GetStepExecutionsByExecutionIdAsync(execution.Id, Arg.Any<CancellationToken>())
            .Returns(stepExecutions);

        var cancelled = await engine.CancelWorkflowAsync(execution.Id);

        Assert.True(cancelled);
        Assert.Equal(WorkflowExecutionStatus.Cancelled, execution.Status);
        Assert.Equal(WorkflowExecutionStatus.Completed, completedStep.Status);
        Assert.Equal(WorkflowExecutionStatus.Failed, failedStep.Status);
        Assert.Equal(WorkflowExecutionStatus.Cancelled, runningStep.Status);
        Assert.Equal(WorkflowExecutionStatus.Cancelled, waitingStep.Status);
        Assert.Equal(WorkflowExecutionStatus.Cancelled, cancelledStep.Status);
        Assert.NotNull(runningStep.CompletedAt);
        Assert.NotNull(waitingStep.CompletedAt);

        await executionRepository.Received(1).UpdateAsync(execution, Arg.Any<CancellationToken>());
        await executionRepository.Received(1).UpdateStepExecutionAsync(runningStep, Arg.Any<CancellationToken>());
        await executionRepository.Received(1).UpdateStepExecutionAsync(waitingStep, Arg.Any<CancellationToken>());
        await executionRepository.DidNotReceive().UpdateStepExecutionAsync(completedStep, Arg.Any<CancellationToken>());
        await executionRepository.DidNotReceive().UpdateStepExecutionAsync(failedStep, Arg.Any<CancellationToken>());
        await executionRepository.DidNotReceive().UpdateStepExecutionAsync(cancelledStep, Arg.Any<CancellationToken>());
        await jobService.Received(1).CancelJobAsync(workflowJobId, Arg.Any<CancellationToken>());
        await notificationService.Received(1).NotifyWorkflowExecutionStatusChangedAsync(
            Arg.Is<WorkflowExecutionStatusChangedNotification>(
                notification => notification.Status == WorkflowExecutionStatus.Cancelled),
            Arg.Any<CancellationToken>());
    }
}
