using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OrderManagement.Common.Application.Idempotency;

namespace OrderManagement.Common.Infrastructure.Idempotency;

internal sealed class IdempotencyRecordConfiguration : IEntityTypeConfiguration<IdempotencyRecord>
{
    public void Configure(EntityTypeBuilder<IdempotencyRecord> builder)
    {
        builder.ToTable("idempotency_records");

        // The composite primary key is what makes a second concurrent request with the same key wait and then lose.
        builder.HasKey(r => new { r.Scope, r.Key });
        builder.Property(r => r.Scope).HasMaxLength(100);
        builder.Property(r => r.Key).HasMaxLength(100);
        builder.Property(r => r.RequestHash).HasColumnType("char(64)");
        builder.Property(r => r.Status).HasMaxLength(20);
        builder.Property(r => r.ResponseBody).HasColumnType("jsonb");
        builder.Property(r => r.Location).HasMaxLength(300);
        builder.Property(r => r.ETag).HasColumnName("etag").HasMaxLength(50);
        builder.HasIndex(r => r.ExpiresAt);
    }
}
