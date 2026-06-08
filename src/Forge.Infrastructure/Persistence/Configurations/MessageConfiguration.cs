using Forge.Domain.Entities;
using Forge.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Forge.Infrastructure.Persistence.Configurations;

public class MessageConfiguration : IEntityTypeConfiguration<Message>
{
    public void Configure(EntityTypeBuilder<Message> builder)
    {
        builder.ToTable("messages");
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).HasColumnName("id").ValueGeneratedOnAdd();
        builder.Property(m => m.SessionId).HasColumnName("session_id").IsRequired();
        builder.Property(m => m.Role)
            .HasColumnName("role")
            .HasMaxLength(20)
            .IsRequired()
            .HasConversion(v => v.ToString().ToLowerInvariant(), v => Enum.Parse<MessageRole>(v, true));
        builder.Property(m => m.Content).HasColumnName("content").HasColumnType("longtext").IsRequired();
        builder.Property(m => m.SequenceIndex).HasColumnName("sequence_index").IsRequired();
        builder.Property(m => m.CreatedAt).HasColumnName("created_at").IsRequired();

        // RG4, RG5: unique composite — guarantees append-only ordering
        builder.HasIndex(m => new { m.SessionId, m.SequenceIndex })
            .IsUnique()
            .HasDatabaseName("ix_messages_session_sequence");

        // RG2: no physical delete in MVP → Restrict prevents accidental cascade
        builder.HasOne<Session>()
               .WithMany()
               .HasForeignKey(m => m.SessionId)
               .OnDelete(DeleteBehavior.Restrict);
    }
}
