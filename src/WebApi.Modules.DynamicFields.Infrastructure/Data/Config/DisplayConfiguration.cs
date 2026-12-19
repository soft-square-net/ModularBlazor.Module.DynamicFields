using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using soft.square.net.WebApi.Modules.DynamicFields.Core.DisplayAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;

namespace soft.square.net.WebApi.Modules.DynamicFields.Infrastructure.Data.Config;

public sealed class DisplayConfiguration : IEntityTypeConfiguration<FieldDisplay>
{
    public void Configure(EntityTypeBuilder<FieldDisplay> display)
    {
        display.ToTable("displays");
        display.Property(d => d.FieldKey).HasMaxLength(FieldRules.KeyMaxLength);
        display.Property(d => d.Key).HasMaxLength(DisplayRules.KeyMaxLength);
        // A display key is unique within its field, per tenant (TenantId: mapped by the platform's TenantDbContext).
        display.HasIndex(nameof(FieldDisplay.TenantId), nameof(FieldDisplay.FieldKey), nameof(FieldDisplay.Key)).IsUnique();
        // Unbounded: a tree of 200 nodes in five devices is larger than any engine's ordinary string column (Oracle: NCLOB).
        display.Property(d => d.DraftJson);
        // The newest revision's titles, for the dynamicfields.displays lookup (set when publishing).
        display.Property(d => d.PublishedTitleAr).HasMaxLength(DisplayRules.TitleMaxLength);
        display.Property(d => d.PublishedTitleEn).HasMaxLength(DisplayRules.TitleMaxLength);
        // The listed version's library metadata (|a|b| lists), for the lookup's filters. Arabic tags: Unicode columns.
        display.Property(d => d.Tags).HasMaxLength(DisplayRules.MaxTags * (DisplayRules.TagMaxLength + 1) + 1);
        display.Property(d => d.Views).HasMaxLength(64);
        display.Property(d => d.PreviewAssetId).HasMaxLength(64);
        display.Property(d => d.CreatedBy).HasMaxLength(DataSchemaConstants.UserIdLength);
        display.Property(d => d.Version).IsConcurrencyToken();
        display.Ignore(d => d.Draft);
        display.Ignore(d => d.Published);

        display.HasMany(d => d.Revisions).WithOne().HasForeignKey("DisplayId").OnDelete(DeleteBehavior.Cascade);
        display.Navigation(d => d.Revisions).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

public sealed class DisplayRevisionConfiguration : IEntityTypeConfiguration<DisplayRevision>
{
    public void Configure(EntityTypeBuilder<DisplayRevision> revision)
    {
        revision.ToTable("display_revisions");
        revision.HasIndex("DisplayId", nameof(DisplayRevision.Number)).IsUnique();
        revision.Property(r => r.Fits).HasMaxLength(32);
        revision.Property(r => r.SnapshotJson);
        revision.Property(r => r.PublishedBy).HasMaxLength(DataSchemaConstants.UserIdLength);
        revision.Ignore(r => r.Snapshot);
    }
}
