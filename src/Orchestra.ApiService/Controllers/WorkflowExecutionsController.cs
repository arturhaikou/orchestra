using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Orchestra.Application.Auth.DTOs;
using Orchestra.Application.Common.Interfaces;
using Orchestra.Application.Workflows.DTOs;
using Orchestra.Application.Workflows.Interfaces;

namespace Orchestra.ApiService.Controllers;

[ApiController]
[Route("v1/workflow-executions")]
[Authorize]
public class WorkflowExecutionsController : ControllerBase
{
    private readonly IWorkflowExecutionService _executionService;
    private readonly IWorkspaceAuthorizationService _workspaceAuthorizationService;
    private readonly ILogger<WorkflowExecutionsController> _logger;

    public WorkflowExecutionsController(
        IWorkflowExecutionService executionService,
        IWorkspaceAuthorizationService workspaceAuthorizationService,
        ILogger<WorkflowExecutionsController> logger)
    {
        _executionService = executionService;
        _workspaceAuthorizationService = workspaceAuthorizationService;
        _logger = logger;
    }

    private IActionResult? ValidateAndExtractUserId(out Guid userId)
    {
        var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrEmpty(userIdClaim) || !Guid.TryParse(userIdClaim, out userId))
        {
            userId = Guid.Empty;
            return Unauthorized(new ErrorResponse("Invalid user token"));
        }

        return null;
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(WorkflowExecutionDto), 200)]
    [ProducesResponseType(typeof(ErrorResponse), 404)]
    [ProducesResponseType(typeof(ErrorResponse), 401)]
    [ProducesResponseType(403)]
    public async Task<IActionResult> GetById(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var validationResult = ValidateAndExtractUserId(out var userId);
        if (validationResult is not null) return validationResult;

        try
        {
            var execution = await _executionService.GetByIdAsync(id, cancellationToken);
            if (execution is null) return NotFound(new ErrorResponse($"Workflow execution {id} not found."));
            if (!await _workspaceAuthorizationService.IsMemberAsync(
                    userId, execution.WorkspaceId, cancellationToken))
                return Forbid();

            return Ok(execution);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting workflow execution {ExecutionId}", id);
            return StatusCode(500, new ErrorResponse("An error occurred retrieving the workflow execution."));
        }
    }

    [HttpGet]
    [ProducesResponseType(typeof(List<WorkflowExecutionDto>), 200)]
    [ProducesResponseType(typeof(ErrorResponse), 401)]
    [ProducesResponseType(403)]
    public async Task<IActionResult> GetByTicket(
        [FromQuery] Guid ticketId,
        CancellationToken cancellationToken = default)
    {
        var validationResult = ValidateAndExtractUserId(out var userId);
        if (validationResult is not null) return validationResult;

        try
        {
            var executions = await _executionService.GetByTicketIdAsync(ticketId, cancellationToken);
            foreach (var workspaceId in executions.Select(execution => execution.WorkspaceId).Distinct())
            {
                if (!await _workspaceAuthorizationService.IsMemberAsync(
                        userId, workspaceId, cancellationToken))
                    return Forbid();
            }

            return Ok(executions);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting workflow executions for ticket {TicketId}", ticketId);
            return StatusCode(500, new ErrorResponse("An error occurred retrieving workflow executions."));
        }
    }
}
