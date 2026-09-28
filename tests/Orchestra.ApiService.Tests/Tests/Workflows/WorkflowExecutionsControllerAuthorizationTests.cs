using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Orchestra.ApiService.Controllers;
using Orchestra.Application.Common.Interfaces;
using Orchestra.Application.Workflows.DTOs;
using Orchestra.Application.Workflows.Interfaces;
using Orchestra.Domain.Enums;

namespace Orchestra.ApiService.Tests.Tests.Workflows;

public class WorkflowExecutionsControllerAuthorizationTests
{
    private readonly IWorkflowExecutionService _executionService = Substitute.For<IWorkflowExecutionService>();
    private readonly IWorkspaceAuthorizationService _workspaceAuthorizationService = Substitute.For<IWorkspaceAuthorizationService>();
    private readonly Guid _userId = Guid.NewGuid();

    private WorkflowExecutionsController CreateController(bool includeUserClaim = true)
    {
        var claims = includeUserClaim
            ? new[] { new Claim(ClaimTypes.NameIdentifier, _userId.ToString()) }
            : [];
        var controller = new WorkflowExecutionsController(
            _executionService,
            _workspaceAuthorizationService,
            NullLogger<WorkflowExecutionsController>.Instance);
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(claims))
            }
        };
        return controller;
    }

    private static WorkflowExecutionDto CreateExecution(Guid? workspaceId = null) => new(
        Guid.NewGuid(),
        Guid.NewGuid(),
        Guid.NewGuid(),
        workspaceId ?? Guid.NewGuid(),
        WorkflowExecutionStatus.Running,
        0,
        DateTime.UtcNow,
        null,
        [],
        null);

    [Fact]
    public async Task GetById_WhenUserIsNotWorkspaceMember_ReturnsForbidden()
    {
        var execution = CreateExecution();
        _executionService.GetByIdAsync(execution.Id, Arg.Any<CancellationToken>())
            .Returns(execution);
        _workspaceAuthorizationService.IsMemberAsync(
                _userId, execution.WorkspaceId, Arg.Any<CancellationToken>())
            .Returns(false);

        var result = await CreateController().GetById(execution.Id);

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task GetById_WhenUserIsWorkspaceMember_ReturnsExecution()
    {
        var execution = CreateExecution();
        _executionService.GetByIdAsync(execution.Id, Arg.Any<CancellationToken>())
            .Returns(execution);
        _workspaceAuthorizationService.IsMemberAsync(
                _userId, execution.WorkspaceId, Arg.Any<CancellationToken>())
            .Returns(true);

        var result = await CreateController().GetById(execution.Id);

        var okResult = Assert.IsType<OkObjectResult>(result);
        Assert.Same(execution, okResult.Value);
    }

    [Fact]
    public async Task GetByTicket_WhenAnyExecutionIsInaccessible_ReturnsForbidden()
    {
        var execution = CreateExecution();
        _executionService.GetByTicketIdAsync(execution.TicketId, Arg.Any<CancellationToken>())
            .Returns([execution]);
        _workspaceAuthorizationService.IsMemberAsync(
                _userId, execution.WorkspaceId, Arg.Any<CancellationToken>())
            .Returns(false);

        var result = await CreateController().GetByTicket(execution.TicketId);

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task GetById_WhenUserClaimIsMissing_ReturnsUnauthorized()
    {
        var result = await CreateController(includeUserClaim: false).GetById(Guid.NewGuid());

        Assert.IsType<UnauthorizedObjectResult>(result);
        await _executionService.DidNotReceive()
            .GetByIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }
}
