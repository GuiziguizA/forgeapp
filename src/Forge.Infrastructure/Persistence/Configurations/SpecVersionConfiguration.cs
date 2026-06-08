using Forge.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Forge.Infrastructure.Persistence.Configurations;

public class SpecVersionConfiguration : IEntityTypeConfiguration<SpecVersion>
{
    public void Configure(EntityTypeBuilder<SpecVersion> builder)
    {
        builder.ToTable("spec_versions");
        builder.HasKey(v => v.Id);
        builder.Property(v => v.Id).HasColumnName("id").ValueGeneratedOnAdd();
        builder.Property(v => v.SessionId).HasColumnName("session_id").IsRequired();
        builder.Property(v => v.VersionNumber).HasColumnName("version_number").IsRequired();
        builder.Property(v => v.Content).HasColumnName("content").HasColumnType("longtext").IsRequired();
        builder.Property(v => v.CreatedAt).HasColumnName("created_at").IsRequired();

        // ADR-006: unique composite, enables MAX(VersionNumber) by index
        builder.HasIndex(v => new { v.SessionId, v.VersionNumber })
            .IsUnique()
            .HasDatabaseName("ix_spec_versions_session_version");

        // RG2: no physical delete in MVP → Restrict prevents accidental cascade
        builder.HasOne<Session>()
               .WithMany()
               .HasForeignKey(v => v.SessionId)
               .OnDelete(DeleteBehavior.Restrict);
    }
}
