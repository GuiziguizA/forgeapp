using Forge.Domain.Entities;
using Forge.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Forge.Infrastructure.Persistence.Configurations;

public class SessionConfiguration : IEntityTypeConfiguration<Session>
{
    public void Configure(EntityTypeBuilder<Session> builder)
    {
        builder.ToTable("sessions");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).HasColumnName("id").ValueGeneratedOnAdd();
        builder.Property(s => s.Title).HasColumnName("title").HasMaxLength(500).IsRequired();
        builder.Property(s => s.Status)
            .HasColumnName("status")
            .HasMaxLength(20)
            .IsRequired()
            .HasConversion(v => v.ToString().ToLowerInvariant(), v => Enum.Parse<SessionStatus>(v, true));
        builder.Property(s => s.JiraProjectKey).HasColumnName("jira_project_key").HasMaxLength(50);
        builder.Property(s => s.InitialContext).HasColumnName("initial_context").HasMaxLength(4000);
        builder.Property(s => s.CurrentSpecContent).HasColumnName("current_spec_content").HasColumnType("longtext");
        builder.Property(s => s.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(s => s.UpdatedAt).HasColumnName("updated_at").IsRequired();

        // CA11: index for paginated list sorted by UpdatedAt DESC, filtered by Status
        builder.HasIndex(s => new { s.Status, s.UpdatedAt }).HasDatabaseName("ix_sessions_status_updated_at");
    }
}
