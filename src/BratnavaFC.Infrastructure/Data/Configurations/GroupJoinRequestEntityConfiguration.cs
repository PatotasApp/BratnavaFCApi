using BratnavaFC.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BratnavaFC.Infrastructure.Data.Configurations;

public sealed class GroupJoinRequestEntityConfiguration : IEntityTypeConfiguration<GroupJoinRequestEntity>
{
    public void Configure(EntityTypeBuilder<GroupJoinRequestEntity> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Status).HasConversion<short>().IsRequired().IsConcurrencyToken();
        builder.Property(x => x.ApprovedAs).HasConversion<short?>();
        builder.HasOne<GroupEntity>().WithMany().HasForeignKey(x => x.GroupId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<UserEntity>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(x => new { x.GroupId, x.UserId })
            .IsUnique().HasFilter("\"Status\" = 1");
        builder.HasIndex(x => new { x.UserId, x.Status });
    }
}
