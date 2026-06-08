using Forge.Domain.Entities;
using Forge.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Forge.Infrastructure.Persistence.Configurations;

public class SpecProposalConfiguration : IEntityTypeConfiguration<SpecProposal>
{
    public void Configure(EntityTypeBuilder<SpecProposal> builder)
    {
        builder.ToTable("spec_proposals");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).HasColumnName("id").ValueGeneratedOnAdd();
        builder.Property(p => p.SessionId).HasColumnName("session_id").IsRequired();
        builder.Property(p => p.AssistantMessageId).HasColumnName("assistant_message_id").IsRequired();
        builder.Property(p => p.BaseSpecHash).HasColumnName("base_spec_hash").HasMaxLength(64).IsRequired();
        builder.Property(p => p.OperationsJson).HasColumnName("operations_json").HasColumnType("longtext").IsRequired();
        builder.Property(p => p.Status)
            .HasColumnName("status")
            .HasMaxLength(20)
            .IsRequired()
            .HasConversion(v => v.ToString(), v => Enum.Parse<SpecProposalStatus>(v, true));
        builder.Property(p => p.EditedByUser).HasColumnName("edited_by_user").IsRequired();
        builder.Property(p => p.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(p => p.AppliedAt).HasColumnName("applied_at");

        // Index sur (session_id, status) — pour lister les propositions pending d'une session (CA7)
        builder.HasIndex(p => new { p.SessionId, p.Status })
            .HasDatabaseName("ix_spec_proposals_session_status");

        // Contrainte UNIQUE sur assistant_message_id — un message produit au plus une proposition
        builder.HasIndex(p => p.AssistantMessageId)
            .IsUnique()
            .HasDatabaseName("uq_spec_proposals_assistant_message");

        // FK vers sessions — DeleteBehavior.Restrict (pattern EF Core Pomelo MariaDB)
        builder.HasOne<Session>()
               .WithMany()
               .HasForeignKey(p => p.SessionId)
               .OnDelete(DeleteBehavior.Restrict);

        // FK vers messages — DeleteBehavior.Restrict
        builder.HasOne<Message>()
               .WithMany()
               .HasForeignKey(p => p.AssistantMessageId)
               .OnDelete(DeleteBehavior.Restrict);
    }
}
