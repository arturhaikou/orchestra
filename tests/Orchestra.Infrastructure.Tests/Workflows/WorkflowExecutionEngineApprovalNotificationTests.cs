using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Orchestra.Application.Agents.Models;
using Orchestra.Application.Agents.Services;
using Orchestra.Application.Common.Interfaces;
using Orchestra.Application.Jobs.Services;
using Orchestra.Application.Tickets.Common;
using Orchestra.Application.Workflows.DTOs;
using Orchestra.Application.Workflows.Interfaces;
using Orchestra.Domain.Entities;
using Orchestra.Domain.Enums;
using Orchestra.Infrastructure.Workflows;

namespace Orchestra.Infrastructure.Tests.Workflows;

public class WorkflowExecutionEngineApprovalNotificationTests
{
    [Fact]
    public async Task StartWorkflowAsync_HumanApprovalStepNotifiesWaitingForInputStatus()
    {
        var workspaceId = Guid.NewGuid();
        var ticket = Ticket.Create(workspaceId, "Approval ticket", "Description", null, null, isInternal: false);
        var definitionId = Guid.NewGuid();
        var workflowJobId = Guid.NewGuid();
        var approvalStep = WorkflowStep.Create(
            Guid.NewGuid(),
            definitionId,
            order: 0,
            agentId: null,
            instructionOverride: null,
            passPreviousOutput: true,
            stepType: WorkflowStepType.HumanApproval);

        var executionRepository = Substitute.For<IWorkflowExecutionRepository>();
        var definitionRepository = Substitute.For<IWorkflowDefinitionRepository>();
        var approvalRepository = Substitute.For<IWorkflowApprovalRequestRepository>();
        var ticketDataAccess = Substitute.For<ITicketDataAccess>();
        var jobService = Substitute.For<IJobService>();
        var notificationService = Substitute.For<INotificationService>();

        ticketDataAccess.GetTicketByIdAsync(ticket.Id, Arg.Any<CancellationToken>())
            .Returns(ticket);
        definitionRepository.GetStepsByDefinitionIdAsync(definitionId, Arg.Any<CancellationToken>())
            .Returns([approvalStep]);
        jobService.CreateWorkflowJobAsync(
                workspaceId,
                "Workflow",
                Arg.Any<Guid>(),
                ticket.Id,
                ticket.Title,
                Arg.Any<CancellationToken>())
            .Returns(workflowJobId);

        var engine = new WorkflowExecutionEngine(
            executionRepository,
            definitionRepository,
            approvalRepository,
            Substitute.For<IAgentRuntimeService>(),
            Substitute.For<IAgentDataAccess>(),
            Substitute.For<IAgentContextBuilder>(),
            ticketDataAccess,
            jobService,
            notificationService,
            Substitute.For<ITicketIdParsingService>(),
            Substitute.For<IWorkflowSystemToolRegistry>(),
            Substitute.For<IWorkspaceAIProviderRepository>(),
            Substitute.For<IChatClientResolver>(),
            Substitute.For<IJobStepWriter>(),
            new WorkflowApprovalDecisionQueue(),
            NullLogger<WorkflowExecutionEngine>.Instance);

        await engine.StartWorkflowAsync(ticket.Id, definitionId);

        await notificationService.Received(1).NotifyWorkflowExecutionStatusChangedAsync(
            Arg.Is<WorkflowExecutionStatusChangedNotification>(
                notification =>
                    notification.WorkspaceId == workspaceId &&
                    notification.TicketId == ticket.Id &&
                    notification.Status == WorkflowExecutionStatus.WaitingForInput),
            Arg.Any<CancellationToken>());
        await notificationService.Received(1).NotifyWorkflowApprovalRequestedAsync(
            Arg.Any<WorkflowApprovalRequestedNotification>(),
            Arg.Any<CancellationToken>());
    }
}
