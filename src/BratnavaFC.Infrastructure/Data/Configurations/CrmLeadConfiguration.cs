using BratnavaFC.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BratnavaFC.Infrastructure.Data.Configurations;

public sealed class CrmLeadConfiguration : IEntityTypeConfiguration<CrmLeadEntity>
{
    public void Configure(EntityTypeBuilder<CrmLeadEntity> builder)
    {
        builder.ToTable("CrmLeads");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.GroupName).HasMaxLength(160).IsRequired();
        builder.Property(x => x.ContactName).HasMaxLength(160).IsRequired();
        builder.Property(x => x.WhatsApp).HasMaxLength(15).IsRequired();
        builder.Property(x => x.Status).HasMaxLength(32).IsRequired();
        builder.Property(x => x.Notes).HasMaxLength(4000).IsRequired();
        builder.Property(x => x.Version).IsConcurrencyToken();
        builder.HasIndex(x => x.AssignedToUserId);
        builder.HasIndex(x => x.Status);
    }
}

public sealed class CrmLeadActivityConfiguration : IEntityTypeConfiguration<CrmLeadActivityEntity>
{
    public void Configure(EntityTypeBuilder<CrmLeadActivityEntity> builder)
    {
        builder.ToTable("CrmLeadActivities");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Description).HasMaxLength(500).IsRequired();
        builder.HasOne<CrmLeadEntity>().WithMany().HasForeignKey(x => x.LeadId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(x => new { x.LeadId, x.CreatedAt });
    }
}
