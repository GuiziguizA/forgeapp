using Forge.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Forge.Infrastructure.Persistence.Configurations;

public class JiraExportConfiguration : IEntityTypeConfiguration<JiraExport>
{
    public void Configure(EntityTypeBuilder<JiraExport> builder)
    {
        builder.ToTable("jira_exports");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).HasColumnName("id").ValueGeneratedOnAdd();
        builder.Property(e => e.SessionId).HasColumnName("session_id").IsRequired();
        builder.Property(e => e.SpecVersionId).HasColumnName("spec_version_id").IsRequired();
        builder.Property(e => e.CaIndex).HasColumnName("ca_index");
        builder.Property(e => e.JiraIssueKey).HasColumnName("jira_issue_key").HasMaxLength(100).IsRequired();
        builder.Property(e => e.JiraIssueType).HasColumnName("jira_issue_type").HasMaxLength(50).IsRequired();
        builder.Property(e => e.ExportedAt).HasColumnName("exported_at").IsRequired();

        // ADR-008: unique composite — idempotence key (SessionId, CaIndex)
        builder.HasIndex(e => new { e.SessionId, e.CaIndex })
            .IsUnique()
            .HasDatabaseName("ix_jira_exports_session_ca_index");

        // RG2: no physical delete in MVP → Restrict prevents accidental cascade
        builder.HasOne<Session>()
               .WithMany()
               .HasForeignKey(e => e.SessionId)
               .OnDelete(DeleteBehavior.Restrict);
    }
}
