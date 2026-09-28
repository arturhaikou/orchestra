using Orchestra.Domain.Enums;

namespace Orchestra.Domain.Entities;

public class WorkflowApprovalRequest
{
    public Guid Id { get; private set; }
    public Guid WorkflowExecutionId { get; private set; }
    public Guid StepExecutionId { get; private set; }
    public Guid WorkspaceId { get; private set; }
    public string? PreviousStepOutput { get; private set; }
    public string? HumanNotes { get; private set; }
    public ApprovalStatus Status { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime? DecidedAt { get; private set; }

    private WorkflowApprovalRequest() { }

    public static WorkflowApprovalRequest Create(
        Guid workflowExecutionId,
        Guid stepExecutionId,
        Guid workspaceId,
        string? previousStepOutput)
    {
        return new WorkflowApprovalRequest
        {
            Id = Guid.NewGuid(),
            WorkflowExecutionId = workflowExecutionId,
            StepExecutionId = stepExecutionId,
            WorkspaceId = workspaceId,
            PreviousStepOutput = previousStepOutput,
            Status = ApprovalStatus.Pending,
            CreatedAt = DateTime.UtcNow
        };
    }

    public void Approve(string? humanNotes)
    {
        HumanNotes = NormalizeNotes(humanNotes);
        Status = ApprovalStatus.Approved;
        DecidedAt = DateTime.UtcNow;
    }

    public void Reject(string? humanNotes)
    {
        HumanNotes = NormalizeNotes(humanNotes);
        Status = ApprovalStatus.Rejected;
        DecidedAt = DateTime.UtcNow;
    }

    public void Cancel()
    {
        Status = ApprovalStatus.Cancelled;
        DecidedAt = DateTime.UtcNow;
    }

    private static string? NormalizeNotes(string? humanNotes) =>
        string.IsNullOrWhiteSpace(humanNotes) ? null : humanNotes.Trim();
}
