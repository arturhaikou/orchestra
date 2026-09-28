namespace Orchestra.Infrastructure.Tests.Domain;

public class WorkflowApprovalRequestTests
{
    [Fact]
    public void ApproveStoresTrimmedHumanNotes()
    {
        var request = WorkflowApprovalRequest.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Previous output");

        request.Approve("  Verify the follow-up.  ");

        Assert.Equal("Verify the follow-up.", request.HumanNotes);
        Assert.Equal(ApprovalStatus.Approved, request.Status);
    }

    [Fact]
    public void RejectTreatsWhitespaceNotesAsAbsent()
    {
        var request = WorkflowApprovalRequest.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Previous output");

        request.Reject("   ");

        Assert.Null(request.HumanNotes);
        Assert.Equal(ApprovalStatus.Rejected, request.Status);
    }

    [Fact]
    public void CancelDoesNotStoreHumanNotes()
    {
        var request = WorkflowApprovalRequest.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Previous output");

        request.Cancel();

        Assert.Null(request.HumanNotes);
        Assert.Equal(ApprovalStatus.Cancelled, request.Status);
    }
}
