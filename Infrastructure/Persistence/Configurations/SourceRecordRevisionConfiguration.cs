using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WarcraftArchive.Api.Domain.Entities.Sync;

namespace WarcraftArchive.Api.Infrastructure.Persistence.Configurations;

public sealed class SourceRecordRevisionConfiguration : IEntityTypeConfiguration<SourceRecordRevision>
{
    public void Configure(EntityTypeBuilder<SourceRecordRevision> entity)
    {
        entity.HasKey(revision => revision.Id);
        entity.HasIndex(revision => new { revision.SourceRecordId, revision.RevisionNumber }).IsUnique();
        entity.HasIndex(revision => revision.SyncRunId);
        entity.Property(revision => revision.PayloadJson).IsRequired().HasColumnType("TEXT");
        entity.Property(revision => revision.PayloadHash).IsRequired().HasMaxLength(64);
        entity.Property(revision => revision.ChangedPathsJson).IsRequired().HasColumnType("TEXT");
        entity.HasOne(revision => revision.SourceRecord)
            .WithMany(record => record.Revisions)
            .HasForeignKey(revision => revision.SourceRecordId)
            .OnDelete(DeleteBehavior.Cascade);
        entity.HasOne(revision => revision.SyncRun)
            .WithMany(run => run.SourceRecordRevisions)
            .HasForeignKey(revision => revision.SyncRunId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
