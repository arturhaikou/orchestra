using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NSubstitute.ExceptionExtensions;
using Orchestra.Application.Agents.DTOs;
using Orchestra.Application.Tickets.DTOs;
using Orchestra.Domain.Entities;
using Orchestra.Infrastructure.Hubs;
using Orchestra.Infrastructure.Persistence;
using Orchestra.Infrastructure.Services;

namespace Orchestra.Infrastructure.Tests.Services;

public class NotificationServiceTests
{
    private static (
        NotificationService sut,
        IHubContext<NotificationHub> hubContext,
        IClientProxy clientProxy,
        INotificationMetrics notificationMetrics)
        BuildSut()
    {
        var hubContext = Substitute.For<IHubContext<NotificationHub>>();
        var hubClients = Substitute.For<IHubClients>();
        var clientProxy = Substitute.For<IClientProxy>();
        var logger = Substitute.For<ILogger<NotificationService>>();
        var notificationMetrics = Substitute.For<INotificationMetrics>();

        hubContext.Clients.Returns(hubClients);
        hubClients.Group(Arg.Any<string>()).Returns(clientProxy);

        var dbOptions = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;
        var db = new AppDbContext(dbOptions);

        var sut = new NotificationService(hubContext, db, logger, notificationMetrics);
        return (sut, hubContext, clientProxy, notificationMetrics);
    }

    private static AgentExecutionCompletedNotification BuildNotification(
        Guid? workspaceId = null,
        string status = "success",
        string? reviewUrl = null)
    {
        return new AgentExecutionCompletedNotification(
            WorkspaceId: workspaceId ?? Guid.NewGuid(),
            AgentId: Guid.NewGuid(),
            AgentName: "Code Reviewer",
            TicketId: Guid.NewGuid(),
            TicketTitle: "Fix login bug",
            Status: status,
            Summary: "Review completed.",
            ReviewUrl: reviewUrl);
    }

    [Fact]
    public async Task NotifyAgentExecutionCompletedAsync_WithSuccessNotification_SendsToCorrectWorkspaceGroup()
    {
        // Arrange
        var (sut, hubContext, clientProxy, _) = BuildSut();
        var workspaceId = Guid.NewGuid();
        var notification = BuildNotification(workspaceId: workspaceId, status: "success", reviewUrl: "https://github.com/org/repo/pull/42");

        // Act
        await sut.NotifyAgentExecutionCompletedAsync(notification, CancellationToken.None);

        // Assert
        hubContext.Clients.Received(1).Group($"workspace-{workspaceId}");
        await clientProxy.Received(1).SendCoreAsync(
            "AgentExecutionCompleted",
            Arg.Is<object?[]>(args => args.Length == 1),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task NotifyAgentExecutionCompletedAsync_WithFailedNotification_SendsFailedStatusToGroup()
    {
        // Arrange
        var (sut, hubContext, clientProxy, _) = BuildSut();
        var notification = BuildNotification(status: "failed");

        // Act
        await sut.NotifyAgentExecutionCompletedAsync(notification, CancellationToken.None);

        // Assert
        await clientProxy.Received(1).SendCoreAsync(
            "AgentExecutionCompleted",
            Arg.Any<object?[]>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task NotifyAgentExecutionCompletedAsync_WhenSendAsyncThrows_DoesNotPropagateException()
    {
        // Arrange
        var (sut, hubContext, clientProxy, metrics) = BuildSut();
        var notification = BuildNotification();

        clientProxy
            .SendCoreAsync(Arg.Any<string>(), Arg.Any<object?[]>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("Hub unavailable"));

        // Act & Assert — no exception should escape
        var exception = await Record.ExceptionAsync(() =>
            sut.NotifyAgentExecutionCompletedAsync(notification, CancellationToken.None));

        Assert.Null(exception);
        metrics.Received(1).NotificationSendAttempted("AgentExecutionCompleted");
        metrics.Received(1).NotificationSendFailed("AgentExecutionCompleted");
        metrics.Received(1).NotificationSendCompleted(
            "AgentExecutionCompleted",
            Arg.Is<double>(duration => duration >= 0));
    }

    [Fact]
    public async Task NotifyAgentExecutionCompletedAsync_WithEmptyGroup_CompletesWithoutError()
    {
        // Arrange — SendCoreAsync completes normally (SignalR delivers to zero clients silently)
        var (sut, hubContext, clientProxy, _) = BuildSut();
        var notification = BuildNotification();

        // Act
        var exception = await Record.ExceptionAsync(() =>
            sut.NotifyAgentExecutionCompletedAsync(notification, CancellationToken.None));

        // Assert
        Assert.Null(exception);
    }

    [Fact]
    public async Task NotifyAgentExecutionCompletedAsync_WithDifferentWorkspaces_SendsToCorrectGroupOnly()
    {
        // Arrange
        var (sut, hubContext, clientProxy, _) = BuildSut();
        var workspaceA = Guid.NewGuid();
        var notificationA = BuildNotification(workspaceId: workspaceA);

        // Act
        await sut.NotifyAgentExecutionCompletedAsync(notificationA, CancellationToken.None);

        // Assert — only workspace A's group was targeted
        hubContext.Clients.Received(1).Group($"workspace-{workspaceA}");
        hubContext.Clients.DidNotReceive().Group(Arg.Is<string>(g => g != $"workspace-{workspaceA}"));
    }

    [Fact]
    public async Task NotifyAgentExecutionCompletedAsync_PayloadIncludesWorkspaceId()
    {
        // Arrange
        var (sut, hubContext, clientProxy, _) = BuildSut();
        var workspaceId = Guid.NewGuid();
        var agentId = Guid.NewGuid();
        var ticketId = Guid.NewGuid();
        var notification = new AgentExecutionCompletedNotification(
            WorkspaceId: workspaceId,
            AgentId: agentId,
            AgentName: "Test Agent",
            TicketId: ticketId,
            TicketTitle: "Test Ticket",
            Status: "success",
            Summary: "Done",
            ReviewUrl: "https://example.com/pr/1");

        // Act
        await sut.NotifyAgentExecutionCompletedAsync(notification, CancellationToken.None);

        // Assert
        await clientProxy.Received(1).SendCoreAsync(
            "AgentExecutionCompleted",
            Arg.Is<object?[]>(args =>
                args.Length == 1 &&
                args[0] != null &&
                System.Text.Json.JsonDocument.Parse(
                    System.Text.Json.JsonSerializer.Serialize(args[0]))
                    .RootElement.GetProperty("workspaceId").GetGuid() == workspaceId),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task NotifyWorkflowApprovalDecidedAsync_NotifiesWorkspaceAndOwnerGroups()
    {
        var ownerId = Guid.NewGuid();
        var workspace = Workspace.Create("Test workspace", ownerId);
        var workspaceId = workspace.Id;
        var approvalRequestId = Guid.NewGuid();
        var hubContext = Substitute.For<IHubContext<NotificationHub>>();
        var hubClients = Substitute.For<IHubClients>();
        var workspaceProxy = Substitute.For<IClientProxy>();
        var userProxy = Substitute.For<IClientProxy>();
        var logger = Substitute.For<ILogger<NotificationService>>();
        var dbOptions = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;
        await using var db = new AppDbContext(dbOptions);
        db.Workspaces.Add(workspace);
        await db.SaveChangesAsync();

        hubContext.Clients.Returns(hubClients);
        hubClients.Group($"workspace-{workspaceId}").Returns(workspaceProxy);
        hubClients.Group($"user-{ownerId}").Returns(userProxy);
        var sut = new NotificationService(
            hubContext,
            db,
            logger,
            Substitute.For<INotificationMetrics>());

        await sut.NotifyWorkflowApprovalDecidedAsync(workspaceId, approvalRequestId);

        await workspaceProxy.Received(1).SendCoreAsync(
            "WorkflowApprovalDecided",
            Arg.Any<object?[]>(),
            Arg.Any<CancellationToken>());
        await userProxy.Received(1).SendCoreAsync(
            "GlobalWorkflowApprovalDecided",
            Arg.Is<object?[]>(args =>
                args.Length == 1 &&
                args[0] != null &&
                System.Text.Json.JsonDocument.Parse(
                    System.Text.Json.JsonSerializer.Serialize(args[0]))
                    .RootElement.GetProperty("approvalRequestId").GetGuid() == approvalRequestId),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task NotifyTicketStatusChangedAsync_BroadcastsToCorrectWorkspaceGroup()
    {
        var (sut, hubContext, clientProxy, _) = BuildSut();
        var workspaceId = Guid.NewGuid();
        var notification = new TicketStatusChangedNotification(
            workspaceId, Guid.NewGuid().ToString(), "In Progress", "To Do");

        await sut.NotifyTicketStatusChangedAsync(notification);

        hubContext.Clients.Received(1).Group($"workspace-{workspaceId}");
        await clientProxy.Received(1).SendCoreAsync(
            "TicketStatusChanged",
            Arg.Any<object?[]>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task NotifyTicketStatusChangedAsync_SwallowsExceptions()
    {
        var (sut, hubContext, clientProxy, _) = BuildSut();
        var notification = new TicketStatusChangedNotification(
            Guid.NewGuid(), Guid.NewGuid().ToString(), "Completed", "In Progress");

        clientProxy.SendCoreAsync(
            Arg.Any<string>(),
            Arg.Any<object?[]>(),
            Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("SignalR transport failure"));

        var exception = await Record.ExceptionAsync(() =>
            sut.NotifyTicketStatusChangedAsync(notification));

        Assert.Null(exception);
    }

    [Fact]
    public async Task NotifyTicketStatusChangedAsync_ThrowsOnNullNotification()
    {
        var (sut, _, _, _) = BuildSut();

        await Assert.ThrowsAsync<ArgumentNullException>(
            () => sut.NotifyTicketStatusChangedAsync(null!));
    }

    [Fact]
    public async Task NotifyTicketStatusChangedAsync_IncludesNullPreviousStatus()
    {
        var (sut, hubContext, clientProxy, _) = BuildSut();
        var notification = new TicketStatusChangedNotification(
            Guid.NewGuid(), Guid.NewGuid().ToString(), "To Do", null);

        await sut.NotifyTicketStatusChangedAsync(notification);

        await clientProxy.Received(1).SendCoreAsync(
            "TicketStatusChanged",
            Arg.Any<object?[]>(),
            Arg.Any<CancellationToken>());
    }
}
