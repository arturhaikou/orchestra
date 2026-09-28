using Orchestra.Domain.Entities;

namespace Orchestra.Application.Common.Interfaces;

public interface IWorkflowApprovalRequestRepository
{
    Task AddAsync(WorkflowApprovalRequest approvalRequest, CancellationToken cancellationToken = default);
    Task<WorkflowApprovalRequest?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<List<WorkflowApprovalRequest>> GetPendingByWorkspaceAsync(Guid workspaceId, CancellationToken cancellationToken = default);
    Task<List<(Guid ApprovalRequestId, Guid WorkspaceId, string WorkspaceName, Guid ExecutionId, Guid TicketId, string TicketTitle, string PreviousStepOutput, DateTime CreatedAt)>> GetGlobalPendingByUserAsync(Guid userId, CancellationToken cancellationToken = default);
    Task UpdateAsync(WorkflowApprovalRequest approvalRequest, CancellationToken cancellationToken = default);
}
