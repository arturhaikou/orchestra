using Orchestra.Infrastructure.Hubs;
using Orchestra.Infrastructure.Services;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute.ExceptionExtensions;

namespace Orchestra.ApiService.Tests.Tests.Hubs;

public class NotificationHubTests
{
    private readonly IWorkspaceAuthorizationService _mockAuthService;
    private readonly IGroupManager _mockGroupManager;
    private readonly HubCallerContext _mockContext;
    private readonly INotificationMetrics _mockMetrics;
    private readonly NotificationHub _hub;

    private readonly Guid _userId = Guid.NewGuid();
    private const string ConnectionId = "test-connection-id-123";

    public NotificationHubTests()
    {
        _mockAuthService = Substitute.For<IWorkspaceAuthorizationService>();
        _mockGroupManager = Substitute.For<IGroupManager>();
        _mockContext = Substitute.For<HubCallerContext>();
        _mockMetrics = Substitute.For<INotificationMetrics>();

        _mockContext.ConnectionId.Returns(ConnectionId);
        _mockContext.ConnectionAborted.Returns(CancellationToken.None);

        var claimsIdentity = new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, _userId.ToString())
        });
        _mockContext.User.Returns(new ClaimsPrincipal(claimsIdentity));

        _hub = new NotificationHub(
            _mockAuthService,
            NullLogger<NotificationHub>.Instance,
            _mockMetrics)
        {
            Context = _mockContext,
            Groups = _mockGroupManager
        };
    }

    [Fact]
    public async Task OnConnectedAsync_RecordsConnectionOpened()
    {
        await _hub.OnConnectedAsync();

        _mockMetrics.Received(1).ConnectionOpened();
    }

    [Fact]
    public async Task OnDisconnectedAsync_RecordsConnectionClosed()
    {
        await _hub.OnDisconnectedAsync(null);

        _mockMetrics.Received(1).ConnectionClosed(false);
    }

    [Fact]
    public async Task OnDisconnectedAsync_WithError_RecordsErrorOutcome()
    {
        await _hub.OnDisconnectedAsync(new InvalidOperationException("Connection lost"));

        _mockMetrics.Received(1).ConnectionClosed(true);
    }

    // ---------------------------------------------------------------
    // JoinWorkspaceGroup — Scenario 1
    // ---------------------------------------------------------------

    [Fact]
    public async Task JoinWorkspaceGroup_WhenUserIsMember_AddsConnectionToGroup()
    {
        // Arrange
        var workspaceId = Guid.NewGuid();
        var expectedGroupName = $"workspace-{workspaceId}";

        _mockAuthService
            .EnsureUserIsMemberAsync(_userId, workspaceId, Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);

        // Act
        await _hub.JoinWorkspaceGroup(workspaceId);

        // Assert
        await _mockGroupManager.Received(1)
            .AddToGroupAsync(ConnectionId, expectedGroupName, Arg.Any<CancellationToken>());
    }

    // ---------------------------------------------------------------
    // JoinWorkspaceGroup — Scenario 2
    // ---------------------------------------------------------------

    [Fact]
    public async Task JoinWorkspaceGroup_WhenUserIsNotMember_ThrowsHubExceptionWithAccessDeniedMessage()
    {
        // Arrange
        var workspaceId = Guid.NewGuid();

        _mockAuthService
            .EnsureUserIsMemberAsync(_userId, workspaceId, Arg.Any<CancellationToken>())
            .ThrowsAsync(new UnauthorizedWorkspaceAccessException(_userId, workspaceId));

        // Act
        var exception = await Assert.ThrowsAsync<HubException>(
            () => _hub.JoinWorkspaceGroup(workspaceId));

        // Assert
        Assert.Equal("Access denied.", exception.Message);
        _mockMetrics.Received(1).GroupJoinFailed("workspace", "unauthorized");
        await _mockGroupManager.DidNotReceive()
            .AddToGroupAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task JoinWorkspaceGroup_WhenAddingToGroupFails_RecordsFailureAndRethrows()
    {
        var workspaceId = Guid.NewGuid();
        _mockAuthService
            .EnsureUserIsMemberAsync(_userId, workspaceId, Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);
        _mockGroupManager
            .AddToGroupAsync(ConnectionId, $"workspace-{workspaceId}", Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("Group manager unavailable"));

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => _hub.JoinWorkspaceGroup(workspaceId));

        _mockMetrics.Received(1).GroupJoinFailed("workspace", "group_operation");
    }

    [Fact]
    public async Task JoinWorkspaceGroup_WhenUserIsNotMember_DoesNotAddConnectionToGroup()
    {
        // Arrange
        var workspaceId = Guid.NewGuid();

        _mockAuthService
            .EnsureUserIsMemberAsync(_userId, workspaceId, Arg.Any<CancellationToken>())
            .ThrowsAsync(new UnauthorizedWorkspaceAccessException(_userId, workspaceId));

        // Act
        await Assert.ThrowsAsync<HubException>(
            () => _hub.JoinWorkspaceGroup(workspaceId));

        // Assert — connection was never added to any group
        await _mockGroupManager.DidNotReceive()
            .AddToGroupAsync(ConnectionId, $"workspace-{workspaceId}", Arg.Any<CancellationToken>());
    }

    // ---------------------------------------------------------------
    // LeaveWorkspaceGroup — Scenario 4
    // ---------------------------------------------------------------

    [Fact]
    public async Task LeaveWorkspaceGroup_WhenCalled_RemovesConnectionFromGroup()
    {
        // Arrange
        var workspaceId = Guid.NewGuid();
        var expectedGroupName = $"workspace-{workspaceId}";

        // Act
        await _hub.LeaveWorkspaceGroup(workspaceId);

        // Assert
        await _mockGroupManager.Received(1)
            .RemoveFromGroupAsync(ConnectionId, expectedGroupName, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task LeaveWorkspaceGroup_WhenCalled_DoesNotCheckMembership()
    {
        // Arrange
        var workspaceId = Guid.NewGuid();

        // Act
        await _hub.LeaveWorkspaceGroup(workspaceId);

        // Assert — no membership check is performed on leave
        await _mockAuthService.DidNotReceive()
            .EnsureUserIsMemberAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        await _mockAuthService.DidNotReceive()
            .ValidateMembershipAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    // ---------------------------------------------------------------
    // JoinWorkspaceGroup — group naming convention
    // ---------------------------------------------------------------

    [Fact]
    public async Task JoinWorkspaceGroup_WhenUserIsMember_UsesCorrectGroupNameFormat()
    {
        // Arrange
        var workspaceId = Guid.Parse("3fa85f64-5717-4562-b3fc-2c963f66afa6");
        var expectedGroupName = "workspace-3fa85f64-5717-4562-b3fc-2c963f66afa6";

        _mockAuthService
            .EnsureUserIsMemberAsync(_userId, workspaceId, Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);

        // Act
        await _hub.JoinWorkspaceGroup(workspaceId);

        // Assert — exact group name format used
        await _mockGroupManager.Received(1)
            .AddToGroupAsync(ConnectionId, expectedGroupName, Arg.Any<CancellationToken>());
    }
}
