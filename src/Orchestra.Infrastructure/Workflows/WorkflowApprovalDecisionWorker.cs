using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Orchestra.Application.Workflows.Interfaces;

namespace Orchestra.Infrastructure.Workflows;

public sealed class WorkflowApprovalDecisionWorker(
    WorkflowApprovalDecisionQueue queue,
    IServiceScopeFactory scopeFactory,
    ILogger<WorkflowApprovalDecisionWorker> logger) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Parallel.ForEachAsync(
            queue.ReadAllAsync(stoppingToken),
            new ParallelOptions
            {
                CancellationToken = stoppingToken,
                MaxDegreeOfParallelism = 4,
            },
            ProcessDecisionAsync);

    private async ValueTask ProcessDecisionAsync(
        WorkflowApprovalDecision decision,
        CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var engine = scope.ServiceProvider.GetRequiredService<IWorkflowExecutionEngine>();

        try
        {
            await engine.ContinueApprovalDecisionAsync(
                decision.ApprovalRequestId,
                decision.Decision,
                cancellationToken,
                decision.HumanNotes);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Failed to continue workflow after approval decision {ApprovalRequestId}",
                decision.ApprovalRequestId);
        }
    }
}
