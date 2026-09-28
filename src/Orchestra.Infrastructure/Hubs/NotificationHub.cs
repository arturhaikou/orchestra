using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using Orchestra.Application.Common.Exceptions;
using Orchestra.Application.Common.Interfaces;
using Orchestra.Infrastructure.Services;
using System.Security.Claims;

namespace Orchestra.Infrastructure.Hubs;

[Authorize]
public class NotificationHub : Hub
{
    private readonly IWorkspaceAuthorizationService _workspaceAuthorizationService;
    private readonly ILogger<NotificationHub> _logger;
    private readonly INotificationMetrics _notificationMetrics;

    public NotificationHub(
        IWorkspaceAuthorizationService workspaceAuthorizationService,
        ILogger<NotificationHub> logger,
        INotificationMetrics notificationMetrics)
    {
        _workspaceAuthorizationService = workspaceAuthorizationService
            ?? throw new ArgumentNullException(nameof(workspaceAuthorizationService));
        _logger = logger
            ?? throw new ArgumentNullException(nameof(logger));
        _notificationMetrics = notificationMetrics
            ?? throw new ArgumentNullException(nameof(notificationMetrics));
    }

    public override async Task OnConnectedAsync()
    {
        await base.OnConnectedAsync();
        _notificationMetrics.ConnectionOpened();
        _logger.LogInformation(
            "SignalR connection established. ConnectionId={ConnectionId}",
            Context.ConnectionId);
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        _notificationMetrics.ConnectionClosed(exception is not null);
        if (exception is null)
        {
            _logger.LogInformation(
                "SignalR connection disconnected. ConnectionId={ConnectionId}",
                Context.ConnectionId);
        }
        else
        {
            _logger.LogWarning(
                exception,
                "SignalR connection disconnected with an error. ConnectionId={ConnectionId}",
                Context.ConnectionId);
        }

        await base.OnDisconnectedAsync(exception);
    }

    public async Task JoinWorkspaceGroup(Guid workspaceId)
    {
        var userIdClaim = Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrEmpty(userIdClaim) || !Guid.TryParse(userIdClaim, out var userId))
        {
            _notificationMetrics.GroupJoinFailed("workspace", "missing_identity");
            _logger.LogWarning(
                "SignalR workspace group join denied without a valid user identifier. ConnectionId={ConnectionId} WorkspaceId={WorkspaceId}",
                Context.ConnectionId, workspaceId);
            throw new HubException("Access denied.");
        }

        try
        {
            await _workspaceAuthorizationService.EnsureUserIsMemberAsync(
                userId, workspaceId, Context.ConnectionAborted);
        }
        catch (UnauthorizedWorkspaceAccessException)
        {
            _notificationMetrics.GroupJoinFailed("workspace", "unauthorized");
            _logger.LogWarning(
                "SignalR access denied to workspace group. ConnectionId={ConnectionId} WorkspaceId={WorkspaceId}",
                Context.ConnectionId, workspaceId);
            throw new HubException("Access denied.");
        }
        catch (Exception ex)
        {
            _notificationMetrics.GroupJoinFailed("workspace", "authorization_error");
            _logger.LogWarning(
                ex,
                "Failed to authorize SignalR workspace group join. ConnectionId={ConnectionId} WorkspaceId={WorkspaceId}",
                Context.ConnectionId, workspaceId);
            throw;
        }

        try
        {
            await Groups.AddToGroupAsync(
                Context.ConnectionId, $"workspace-{workspaceId}", Context.ConnectionAborted);
        }
        catch (Exception ex)
        {
            _notificationMetrics.GroupJoinFailed("workspace", "group_operation");
            _logger.LogWarning(
                ex,
                "Failed to add SignalR connection to workspace group. ConnectionId={ConnectionId} WorkspaceId={WorkspaceId}",
                Context.ConnectionId, workspaceId);
            throw;
        }

        _logger.LogDebug(
            "SignalR client joined workspace group. ConnectionId={ConnectionId} WorkspaceId={WorkspaceId}",
            Context.ConnectionId, workspaceId);
    }

    public async Task LeaveWorkspaceGroup(Guid workspaceId)
    {
        await Groups.RemoveFromGroupAsync(
            Context.ConnectionId, $"workspace-{workspaceId}", Context.ConnectionAborted);

        _logger.LogDebug(
            "SignalR client left workspace group. ConnectionId={ConnectionId} WorkspaceId={WorkspaceId}",
            Context.ConnectionId, workspaceId);
    }

    public async Task JoinUserGroup()
    {
        var userIdClaim = Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrEmpty(userIdClaim))
        {
            _notificationMetrics.GroupJoinFailed("user", "missing_identity");
            _logger.LogWarning(
                "SignalR user group join denied without a user identifier. ConnectionId={ConnectionId}",
                Context.ConnectionId);
            throw new HubException("Access denied.");
        }

        try
        {
            await Groups.AddToGroupAsync(
                Context.ConnectionId, $"user-{userIdClaim.ToLower()}", Context.ConnectionAborted);
        }
        catch (Exception ex)
        {
            _notificationMetrics.GroupJoinFailed("user", "group_operation");
            _logger.LogWarning(
                ex,
                "Failed to add SignalR connection to user group. ConnectionId={ConnectionId}",
                Context.ConnectionId);
            throw;
        }

        _logger.LogDebug(
            "SignalR client joined user group. ConnectionId={ConnectionId} UserId={UserId}",
            Context.ConnectionId, userIdClaim);
    }

    public async Task LeaveUserGroup()
    {
        var userIdClaim = Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrEmpty(userIdClaim))
            return;

        await Groups.RemoveFromGroupAsync(
            Context.ConnectionId, $"user-{userIdClaim.ToLower()}", Context.ConnectionAborted);

        _logger.LogDebug(
            "SignalR client left user group. ConnectionId={ConnectionId} UserId={UserId}",
            Context.ConnectionId, userIdClaim);
    }
}
