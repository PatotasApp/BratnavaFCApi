using BratnavaFC.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BratnavaFC.Infrastructure.Data.Configurations;

public sealed class PlatformUserActivityConfiguration : IEntityTypeConfiguration<PlatformUserActivityEntity>
{
    public void Configure(EntityTypeBuilder<PlatformUserActivityEntity> builder)
    {
        builder.ToTable("PlatformUserActivity");
        builder.HasKey(x => x.UserId);
        builder.HasOne<UserEntity>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(x => x.LastSeenAt);
    }
}

public sealed class PlatformAccountDeletionConfiguration : IEntityTypeConfiguration<PlatformAccountDeletionEntity>
{
    public void Configure(EntityTypeBuilder<PlatformAccountDeletionEntity> builder)
    {
        builder.ToTable("PlatformAccountDeletions");
        builder.HasKey(x => x.Id);
        builder.HasIndex(x => x.DeletedAt);
    }
}

public sealed class PlatformAnalyticsCoverageConfiguration : IEntityTypeConfiguration<PlatformAnalyticsCoverageEntity>
{
    public void Configure(EntityTypeBuilder<PlatformAnalyticsCoverageEntity> builder)
    {
        builder.ToTable("PlatformAnalyticsCoverage");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
    }
}
