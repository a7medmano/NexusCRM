using NexusCRM.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace NexusCRM.Infrastructure.Persistence.Configurations;

public sealed class JobRecordConfiguration : IEntityTypeConfiguration<JobRecord>
{
    public void Configure(EntityTypeBuilder<JobRecord> builder)
    {
        builder.ToTable("jobs");
        builder.HasKey(job => job.Id);

        builder.Property(job => job.TenantId).IsRequired();
        builder.Property(job => job.Type).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(job => job.Payload).HasColumnType("jsonb").IsRequired();
        builder.Property(job => job.Status).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(job => job.DeduplicationKey).HasMaxLength(120);
        builder.Property(job => job.LastError).HasMaxLength(1000);

        // The worker asks "what is queued and due?", so the index is exactly that question.
        builder.HasIndex(job => new { job.Status, job.RunAfter });

        // One job per deduplication key per tenant, so a retried request cannot double-enqueue.
        builder.HasIndex(job => new { job.TenantId, job.DeduplicationKey })
            .IsUnique()
            .HasFilter("\"DeduplicationKey\" IS NOT NULL");
    }
}

public sealed class IdempotencyRecordConfiguration : IEntityTypeConfiguration<IdempotencyRecord>
{
    public void Configure(EntityTypeBuilder<IdempotencyRecord> builder)
    {
        builder.ToTable("idempotency_records");
        builder.HasKey(record => record.Id);

        builder.Property(record => record.TenantId).IsRequired();
        builder.Property(record => record.Key).HasMaxLength(IdempotencyRecord.KeyMaxLength).IsRequired();
        builder.Property(record => record.RequestHash).HasMaxLength(64).IsRequired();
        builder.Property(record => record.ResponseBody).HasColumnType("text");

        // The uniqueness is per tenant: tenant A's key cannot collide with tenant B's.
        builder.HasIndex(record => new { record.TenantId, record.Key }).IsUnique();
    }
}

public sealed class AuditEventConfiguration : IEntityTypeConfiguration<AuditEvent>
{
    public void Configure(EntityTypeBuilder<AuditEvent> builder)
    {
        builder.ToTable("audit_events");
        builder.HasKey(audit => audit.Id);

        builder.Property(audit => audit.TenantId).IsRequired();
        builder.Property(audit => audit.Action).HasMaxLength(AuditEvent.ActionMaxLength).IsRequired();
        builder.Property(audit => audit.EntityType).HasMaxLength(AuditEvent.EntityTypeMaxLength).IsRequired();
        builder.Property(audit => audit.Metadata).HasMaxLength(AuditEvent.MetadataMaxLength);

        builder.HasIndex(audit => new { audit.TenantId, audit.CreatedAt });
    }
}
