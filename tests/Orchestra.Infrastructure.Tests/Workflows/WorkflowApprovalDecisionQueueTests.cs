using Orchestra.Domain.Enums;
using Orchestra.Infrastructure.Workflows;

namespace Orchestra.Infrastructure.Tests.Workflows;

public class WorkflowApprovalDecisionQueueTests
{
    [Fact]
    public async Task EnqueueAsyncMakesTheDecisionAvailableToTheWorker()
    {
        var queue = new WorkflowApprovalDecisionQueue();
        var expected = new WorkflowApprovalDecision(Guid.NewGuid(), ApprovalDecision.Approve, "Please verify the changes.");
        using var cancellationTokenSource = new CancellationTokenSource(TimeSpan.FromSeconds(1));
        await using var reader = queue.ReadAllAsync(cancellationTokenSource.Token).GetAsyncEnumerator();

        await queue.EnqueueAsync(expected, cancellationTokenSource.Token);

        Assert.True(await reader.MoveNextAsync());
        Assert.Equal(expected, reader.Current);
    }
}
