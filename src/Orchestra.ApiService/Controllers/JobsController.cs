using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Orchestra.Application.Common.Interfaces;
using Orchestra.Application.Jobs.DTOs;
using Orchestra.Application.Jobs.Services;
using Orchestra.Application.Workflows.Interfaces;
using Orchestra.Domain.Enums;
using StackExchange.Redis;

namespace Orchestra.ApiService.Controllers;

[ApiController]
[Route("v1/jobs")]
[Authorize]
public class JobsController : ControllerBase
{
    private readonly IJobService _jobService;
    private readonly IWorkspaceAuthorizationService _workspaceAuthorizationService;
    private readonly IWorkflowExecutionEngine _workflowExecutionEngine;
    private readonly IConnectionMultiplexer _redis;

    public JobsController(
        IJobService jobService,
        IWorkspaceAuthorizationService workspaceAuthorizationService,
        IWorkflowExecutionEngine workflowExecutionEngine,
        IConnectionMultiplexer redis)
    {
        _jobService = jobService;
        _workspaceAuthorizationService = workspaceAuthorizationService;
        _workflowExecutionEngine = workflowExecutionEngine;
        _redis = redis;
    }

    [HttpGet]
    public async Task<IActionResult> GetJobs(
        [FromQuery] Guid workspaceId,
        [FromQuery] JobStatus? status = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrEmpty(userIdClaim) || !Guid.TryParse(userIdClaim, out var userId))
            return Unauthorized();

        if (!await _workspaceAuthorizationService.IsMemberAsync(userId, workspaceId, cancellationToken))
            return Forbid();

        var query = new GetJobsQuery(status, page, pageSize);
        var result = await _jobService.GetJobsAsync(workspaceId, query, cancellationToken);
        return Ok(result);
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetJob(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrEmpty(userIdClaim) || !Guid.TryParse(userIdClaim, out var userId))
            return Unauthorized();

        var job = await _jobService.GetJobAsync(id, cancellationToken);
        if (job is null)
            return NotFound();

        if (!await _workspaceAuthorizationService.IsMemberAsync(userId, job.WorkspaceId, cancellationToken))
            return Forbid();

        return Ok(job);
    }

    [HttpPost("{id:guid}/cancel")]
    public async Task<IActionResult> CancelJob(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrEmpty(userIdClaim) || !Guid.TryParse(userIdClaim, out var userId))
            return Unauthorized();

        var job = await _jobService.GetJobAsync(id, cancellationToken);
        if (job is null)
            return NotFound();

        if (!await _workspaceAuthorizationService.IsMemberAsync(userId, job.WorkspaceId, cancellationToken))
            return Forbid();

        bool cancelled;
        if (job.WorkflowExecutionId.HasValue && job.ParentJobId is null)
            cancelled = await _workflowExecutionEngine.CancelWorkflowAsync(job.WorkflowExecutionId.Value, cancellationToken);
        else
            cancelled = await _jobService.CancelJobAsync(id, cancellationToken);

        if (!cancelled)
            return Conflict(new { message = "Job is already in a terminal state." });

        return NoContent();
    }

    [HttpPost("{id:guid}/messages")]
    public async Task<IActionResult> SendMessage(
        Guid id,
        [FromBody] SendJobMessageRequest request,
        CancellationToken cancellationToken = default)
    {
        var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrEmpty(userIdClaim) || !Guid.TryParse(userIdClaim, out var userId))
            return Unauthorized();

        var job = await _jobService.GetJobAsync(id, cancellationToken);
        if (job is null)
            return NotFound();

        if (!await _workspaceAuthorizationService.IsMemberAsync(userId, job.WorkspaceId, cancellationToken))
            return Forbid();

        if (job.Status is not (JobStatus.Completed or JobStatus.Failed))
            return BadRequest(new { message = "Follow-up messages can only be sent to completed or failed jobs." });

        if (job.WorkflowExecutionId.HasValue)
            return BadRequest(new { message = "Follow-up messages are not supported for workflow jobs." });

        if (string.IsNullOrWhiteSpace(request?.Content))
            return BadRequest(new { message = "Message content cannot be empty." });

        var payload = JsonSerializer.Serialize(new { JobId = id, Message = request.Content });
        await _redis.GetSubscriber().PublishAsync(RedisChannel.Literal("job-follow-up"), payload);

        return Ok(new SendJobMessageResponse(id));
    }
}
