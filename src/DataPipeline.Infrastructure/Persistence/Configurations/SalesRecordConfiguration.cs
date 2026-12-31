using DataPipeline.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DataPipeline.Infrastructure.Persistence.Configurations;

internal class SalesRecordConfiguration : IEntityTypeConfiguration<SalesRecord>
{
    public void Configure(EntityTypeBuilder<SalesRecord> builder)
    {
        builder.ToTable("Records");
        builder.Property(r => r.OrderNumber).HasMaxLength(SalesRecord.OrderNumberMaxLength);
        builder.Property(r => r.ProductSku).HasMaxLength(SalesRecord.ProductSkuMaxLength);
        builder.Property(r => r.ProductName).HasMaxLength(SalesRecord.ProductNameMaxLength);
        builder.Property(r => r.UnitPrice).HasPrecision(18, 2);
        builder.Property(r => r.CustomerEmail).HasMaxLength(SalesRecord.CustomerEmailMaxLength);

        // Stops the same sale being stored twice, even when a file is imported again.
        builder.HasIndex(r => new { r.OrderNumber, r.ProductSku }).IsUnique();

        builder.HasOne<ImportJob>().WithMany().HasForeignKey(r => r.ImportJobId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
