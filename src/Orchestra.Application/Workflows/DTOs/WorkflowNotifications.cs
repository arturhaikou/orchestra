using Orchestra.Domain.Enums;

namespace Orchestra.Application.Workflows.DTOs;

public record WorkflowStepStartedNotification(
    Guid WorkspaceId,
    Guid WorkflowExecutionId,
    Guid TicketId,
    int StepIndex
);

public record WorkflowStepCompletedNotification(
    Guid WorkspaceId,
    Guid WorkflowExecutionId,
    Guid TicketId,
    int StepIndex,
    WorkflowExecutionStatus Status
);

public record WorkflowExecutionStatusChangedNotification(
    Guid WorkspaceId,
    Guid WorkflowExecutionId,
    Guid TicketId,
    WorkflowExecutionStatus Status
);

public record WorkflowStepJobAssignedNotification(
    Guid WorkspaceId,
    Guid WorkflowExecutionId,
    Guid TicketId,
    int StepIndex,
    Guid JobId
);

public record WorkflowTicketSwitchedNotification(
    Guid WorkspaceId,
    Guid WorkflowExecutionId,
    Guid WorkflowId,
    Guid PreviousTicketId,
    Guid NewTicketId,
    string ExternalTicketKey
);

public record WorkflowApprovalRequestedNotification(
    Guid WorkspaceId,
    Guid WorkflowExecutionId,
    Guid TicketId,
    int StepIndex,
    Guid ApprovalRequestId
);

public record GlobalWorkflowApprovalRequestedNotification(
    Guid OwnerId,
    Guid WorkspaceId,
    Guid WorkflowExecutionId,
    Guid TicketId,
    string TicketTitle,
    string PreviousStepName,
    string? PreviousStepOutput,
    Guid ApprovalRequestId
);
