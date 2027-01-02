using Microsoft.EntityFrameworkCore;

namespace DMS_BAPL_Data.DBModels;

public partial class BapldmsvadContext
{
    public virtual DbSet<B2BJobCardEstimateLink> B2BJobCardEstimateLinks { get; set; } = null!;

    partial void OnModelCreatingPartial(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<B2BJobCardEstimateLink>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.ToTable("B2BJobCardEstimateLink");
            entity.HasIndex(x => x.B2BJobCardId).IsUnique();
            entity.HasIndex(x => x.EstimateId);
            entity.Property(x => x.EstimationNo).HasMaxLength(50).IsRequired();
            entity.Property(x => x.DealerCode).HasMaxLength(30).IsRequired();
            entity.Property(x => x.CreatedAt).HasColumnType("datetime2");
            entity.HasOne<EstimateHeader>()
                .WithMany()
                .HasForeignKey(x => x.EstimateId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        ConfigureDealerScopeFilters(modelBuilder);
    }
}
