using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Orchestra.Domain.Entities;

namespace Orchestra.Infrastructure.Persistence.Configurations;

public class AIUsageRecordConfiguration : IEntityTypeConfiguration<AIUsageRecord>
{
    public void Configure(EntityTypeBuilder<AIUsageRecord> builder)
    {
        builder.ToTable("AIUsageRecords");

        builder.HasKey(r => r.Id);

        builder.Property(r => r.Model)
            .IsRequired()
            .HasMaxLength(256);

        builder.Property(r => r.Provider)
            .HasConversion<int>();

        builder.Property(r => r.EstimatedCostUsd)
            .HasPrecision(18, 8);

        builder.Property(r => r.FilesModified)
            .HasColumnType("text");

        builder.Property(r => r.Initiator)
            .HasMaxLength(128);

        builder.HasIndex(r => r.CreatedAt);
        builder.HasIndex(r => r.JobId);
    }
}
