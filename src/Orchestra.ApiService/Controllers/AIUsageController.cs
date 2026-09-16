using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Orchestra.Application.Common.Interfaces;
using System.Security.Claims;

namespace Orchestra.ApiService.Controllers;

[ApiController]
[Route("v1/ai-usage")]
[Authorize]
public class AIUsageController : ControllerBase
{
    private readonly IAIUsageDataAccess _usageDataAccess;
    private readonly IWorkspaceAuthorizationService _workspaceAuthorizationService;

    public AIUsageController(
        IAIUsageDataAccess usageDataAccess,
        IWorkspaceAuthorizationService workspaceAuthorizationService)
    {
        _usageDataAccess = usageDataAccess;
        _workspaceAuthorizationService = workspaceAuthorizationService;
    }

    [HttpGet]
    public async Task<IActionResult> GetUsage(
        [FromQuery] DateTime? from = null,
        [FromQuery] DateTime? to = null,
        [FromQuery] Guid? workspaceId = null,
        CancellationToken cancellationToken = default)
    {
        var fromDate = from ?? DateTime.UtcNow.AddDays(-7);
        var toDate = to ?? DateTime.UtcNow;

        var records = await _usageDataAccess.GetByDateRangeAsync(fromDate, toDate, workspaceId, cancellationToken);
        return Ok(records);
    }

    [HttpGet("job/{jobId:guid}")]
    public async Task<IActionResult> GetUsageByJob(
        Guid jobId,
        CancellationToken cancellationToken = default)
    {
        var records = await _usageDataAccess.GetByJobIdAsync(jobId, cancellationToken);
        return Ok(records);
    }

    [HttpGet("summary")]
    public async Task<IActionResult> GetSummary(
        [FromQuery] DateTime? from = null,
        [FromQuery] DateTime? to = null,
        [FromQuery] Guid? workspaceId = null,
        CancellationToken cancellationToken = default)
    {
        var fromDate = from ?? DateTime.UtcNow.AddDays(-7);
        var toDate = to ?? DateTime.UtcNow;

        var summary = await _usageDataAccess.GetSummaryAsync(fromDate, toDate, workspaceId, cancellationToken);
        return Ok(summary);
    }
}
