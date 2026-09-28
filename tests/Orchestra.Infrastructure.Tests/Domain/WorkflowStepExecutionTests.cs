using Orchestra.Domain.Entities;
using Orchestra.Domain.Enums;

namespace Orchestra.Infrastructure.Tests.Domain;

public class WorkflowStepExecutionTests
{
    [Fact]
    public void MarkRunningRestartsTheCurrentAttemptWithoutLosingItsJob()
    {
        var jobId = Guid.NewGuid();
        var stepExecution = WorkflowStepExecution.Create(Guid.NewGuid(), 0);
        stepExecution.AssignJob(jobId);
        stepExecution.MarkCompleted("First response");
        var firstStartedAt = stepExecution.StartedAt;
        var firstCompletedAt = stepExecution.CompletedAt;

        stepExecution.MarkRunning();

        Assert.Equal(WorkflowExecutionStatus.Running, stepExecution.Status);
        Assert.Equal(jobId, stepExecution.JobId);
        Assert.True(stepExecution.StartedAt >= firstStartedAt);
        Assert.Null(stepExecution.CompletedAt);
        Assert.NotNull(firstCompletedAt);
    }
}
