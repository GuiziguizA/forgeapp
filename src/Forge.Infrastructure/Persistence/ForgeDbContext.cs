using Forge.Domain.Entities;
using Forge.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;

namespace Forge.Infrastructure.Persistence;

public class ForgeDbContext : DbContext
{
    public ForgeDbContext(DbContextOptions<ForgeDbContext> options) : base(options) { }

    public DbSet<Session> Sessions => Set<Session>();
    public DbSet<Message> Messages => Set<Message>();
    public DbSet<SpecVersion> SpecVersions => Set<SpecVersion>();
    public DbSet<JiraExport> JiraExports => Set<JiraExport>();
    public DbSet<SpecProposal> SpecProposals => Set<SpecProposal>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfiguration(new SessionConfiguration());
        modelBuilder.ApplyConfiguration(new MessageConfiguration());
        modelBuilder.ApplyConfiguration(new SpecVersionConfiguration());
        modelBuilder.ApplyConfiguration(new JiraExportConfiguration());
        modelBuilder.ApplyConfiguration(new SpecProposalConfiguration());
    }
}
