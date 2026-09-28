using Microsoft.EntityFrameworkCore;
using Orchestra.Application.Common.Interfaces;
using Orchestra.Domain.Entities;
using Orchestra.Infrastructure.Persistence;

namespace Orchestra.Infrastructure.Repositories;

public class WorkflowApprovalRequestRepository : IWorkflowApprovalRequestRepository
{
    private readonly AppDbContext _context;

    public WorkflowApprovalRequestRepository(AppDbContext context)
    {
        _context = context;
    }

    public async Task AddAsync(WorkflowApprovalRequest approvalRequest, CancellationToken cancellationToken = default)
    {
        await _context.WorkflowApprovalRequests.AddAsync(approvalRequest, cancellationToken);
        await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task<WorkflowApprovalRequest?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await _context.WorkflowApprovalRequests.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);
    }

    public async Task<List<WorkflowApprovalRequest>> GetPendingByWorkspaceAsync(Guid workspaceId, CancellationToken cancellationToken = default)
    {
        return await _context.WorkflowApprovalRequests
            .Where(r => r.WorkspaceId == workspaceId && r.Status == Orchestra.Domain.Enums.ApprovalStatus.Pending)
            .ToListAsync(cancellationToken);
    }

    public async Task<List<(Guid ApprovalRequestId, Guid WorkspaceId, string WorkspaceName, Guid ExecutionId, Guid TicketId, string TicketTitle, string PreviousStepOutput, DateTime CreatedAt)>> GetGlobalPendingByUserAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var pendingApprovals = await _context.WorkflowApprovalRequests
            .AsNoTracking()
            .Where(r => r.Status == Orchestra.Domain.Enums.ApprovalStatus.Pending)
            .ToListAsync(cancellationToken);

        var workspaces = await _context.Workspaces
            .AsNoTracking()
            .Where(w => w.OwnerId == userId)
            .ToListAsync(cancellationToken);

        var workspaceIds = workspaces.Select(w => w.Id).ToHashSet();

        var approvalIds = pendingApprovals
            .Where(a => workspaceIds.Contains(a.WorkspaceId))
            .Select(a => a.Id)
            .ToList();

        var executions = await _context.WorkflowExecutions
            .AsNoTracking()
            .Where(e => _context.WorkflowApprovalRequests.Where(r => approvalIds.Contains(r.Id)).Select(r => r.WorkflowExecutionId).Contains(e.Id))
            .ToListAsync(cancellationToken);

        var tickets = await _context.Tickets
            .AsNoTracking()
            .Where(t => executions.Select(e => e.TicketId).Contains(t.Id))
            .ToListAsync(cancellationToken);

        var result = new List<(Guid, Guid, string, Guid, Guid, string, string, DateTime)>();

        foreach (var approval in pendingApprovals.Where(a => workspaceIds.Contains(a.WorkspaceId)))
        {
            var workspace = workspaces.FirstOrDefault(w => w.Id == approval.WorkspaceId);
            var execution = executions.FirstOrDefault(e => e.Id == approval.WorkflowExecutionId);
            var ticket = tickets.FirstOrDefault(t => t.Id == execution?.TicketId);

            if (workspace != null && execution != null && ticket != null)
            {
                result.Add((
                    approval.Id,
                    workspace.Id,
                    workspace.Name,
                    execution.Id,
                    ticket.Id,
                    ticket.Title,
                    approval.PreviousStepOutput ?? string.Empty,
                    approval.CreatedAt
                ));
            }
        }

        return result;
    }

    public async Task UpdateAsync(WorkflowApprovalRequest approvalRequest, CancellationToken cancellationToken = default)
    {
        _context.WorkflowApprovalRequests.Update(approvalRequest);
        await _context.SaveChangesAsync(cancellationToken);
    }
}
