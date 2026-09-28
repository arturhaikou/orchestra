using System.Threading.Channels;
using Orchestra.Domain.Enums;

namespace Orchestra.Infrastructure.Workflows;

public sealed class WorkflowApprovalDecisionQueue
{
    private readonly Channel<WorkflowApprovalDecision> _channel = Channel.CreateUnbounded<WorkflowApprovalDecision>(
        new UnboundedChannelOptions { SingleReader = true });

    public ValueTask EnqueueAsync(WorkflowApprovalDecision decision, CancellationToken cancellationToken = default) =>
        _channel.Writer.WriteAsync(decision, cancellationToken);

    public IAsyncEnumerable<WorkflowApprovalDecision> ReadAllAsync(CancellationToken cancellationToken) =>
        _channel.Reader.ReadAllAsync(cancellationToken);
}

public sealed record WorkflowApprovalDecision(Guid ApprovalRequestId, ApprovalDecision Decision, string? HumanNotes = null);
