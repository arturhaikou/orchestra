using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Orchestra.Domain.Entities;

namespace Orchestra.Infrastructure.Persistence.Configurations;

public class WorkflowApprovalRequestConfiguration : IEntityTypeConfiguration<WorkflowApprovalRequest>
{
    public void Configure(EntityTypeBuilder<WorkflowApprovalRequest> builder)
    {
        builder.HasKey(x => x.Id);

        builder.Property(x => x.PreviousStepOutput)
            .HasColumnType("text");

        builder.Property(x => x.HumanNotes)
            .HasColumnType("text");

        builder.Property(x => x.Status)
            .HasConversion<int>();

        builder.HasIndex(x => new { x.WorkspaceId, x.Status });
        builder.HasIndex(x => x.WorkflowExecutionId);
        builder.HasIndex(x => x.StepExecutionId);
    }
}
