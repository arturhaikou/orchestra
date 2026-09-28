using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Orchestra.Application.Common.Interfaces;
using Orchestra.Application.Workflows.Interfaces;
using Orchestra.Domain.Enums;

namespace Orchestra.ApiService.Controllers;

[ApiController]
[Authorize]
[Route("v1")]
public class WorkflowApprovalsController(
    IWorkflowApprovalRequestRepository approvalRepository,
    IWorkflowExecutionEngine executionEngine,
    INotificationService notificationService) : ControllerBase
{
    [HttpGet("workflow-approvals/{id:guid}")]
    public async Task<IActionResult> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        var approval = await approvalRepository.GetByIdAsync(id, cancellationToken);
        if (approval is null)
            return NotFound();

        return Ok(new
        {
            approval.Id,
            approval.WorkflowExecutionId,
            approval.StepExecutionId,
            approval.WorkspaceId,
            approval.PreviousStepOutput,
            approval.HumanNotes,
            approval.Status,
            approval.CreatedAt,
            approval.DecidedAt
        });
    }

    [HttpGet("workspaces/{workspaceId:guid}/workflow-approvals")]
    public async Task<IActionResult> GetPendingAsync(
        Guid workspaceId,
        CancellationToken cancellationToken)
    {
        var approvals = await approvalRepository.GetPendingByWorkspaceAsync(workspaceId, cancellationToken);

        return Ok(approvals.Select(a => new
        {
            a.Id,
            a.WorkflowExecutionId,
            a.StepExecutionId,
            a.WorkspaceId,
            a.PreviousStepOutput,
            a.Status,
            a.CreatedAt
        }));
    }

    [HttpGet("workflow-approvals/global-pending")]
    public async Task<IActionResult> GetGlobalPendingAsync(CancellationToken cancellationToken)
    {
        var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (!Guid.TryParse(userIdClaim, out var userId))
            return Unauthorized();

        var approvals = await approvalRepository.GetGlobalPendingByUserAsync(userId, cancellationToken);

        return Ok(approvals.Select(a => new
        {
            approvalRequestId = a.ApprovalRequestId,
            workspaceId = a.WorkspaceId,
            workspaceName = a.WorkspaceName,
            executionId = a.ExecutionId,
            ticketId = a.TicketId,
            ticketTitle = a.TicketTitle,
            previousStepOutput = a.PreviousStepOutput,
            createdAt = a.CreatedAt
        }));
    }

    [HttpPost("workflow-approvals/{approvalRequestId:guid}/decision")]
    public async Task<IActionResult> SubmitDecisionAsync(
        Guid approvalRequestId,
        [FromBody] ApprovalDecisionRequest request,
        CancellationToken cancellationToken)
    {
        var approval = await approvalRepository.GetByIdAsync(approvalRequestId, cancellationToken);
        if (approval is null)
            return NotFound();

        if (approval.Status != ApprovalStatus.Pending)
            return Conflict("Approval request has already been decided.");

        if (!Enum.TryParse<ApprovalDecision>(request.Decision, ignoreCase: true, out var decision))
            return BadRequest("Invalid decision value. Must be: Approve, Reject, or Cancel.");

        if (decision is not (ApprovalDecision.Approve or ApprovalDecision.Reject or ApprovalDecision.Cancel))
            return BadRequest("Invalid decision value. Must be: Approve, Reject, or Cancel.");

        try
        {
            var accepted = await executionEngine.HandleApprovalDecisionAsync(
                approvalRequestId,
                decision,
                cancellationToken,
                request.HumanNotes);
            if (!accepted)
                return Conflict("Approval request has already been decided.");

            await notificationService.NotifyWorkflowApprovalDecidedAsync(
                approval.WorkspaceId,
                approvalRequestId,
                cancellationToken);

            return NoContent();
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { error = "Failed to process approval decision", details = ex.Message });
        }
    }

    public sealed record ApprovalDecisionRequest(string Decision, string? HumanNotes = null);
}
