using Forge.Api.Tests.Fakes;
using Forge.Application.Interfaces;
using Forge.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Forge.Api.Tests.Infrastructure;

/// <summary>
/// WebApplicationFactory configurée pour les tests d'intégration HTTP.
/// Remplace ForgeDbContext par SQLite InMemory (pattern DEC-20260606-1820)
/// et IClaudeRunner par FakeClaudeRunner.
/// </summary>
public sealed class ForgeWebApplicationFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection _connection;

    public ForgeWebApplicationFactory()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureServices(services =>
        {
            // 1. Retirer l'enregistrement DbContext existant (Pomelo/MariaDB)
            services.RemoveAll<DbContextOptions<ForgeDbContext>>();
            services.RemoveAll<ForgeDbContext>();
            // Retirer aussi l'enregistrement générique DbContextOptions si présent
            var descriptor = services.FirstOrDefault(d =>
                d.ServiceType == typeof(DbContextOptions<ForgeDbContext>));
            if (descriptor != null) services.Remove(descriptor);

            // 2. Ré-enregistrer ForgeDbContext sur SQLite InMemory
            services.AddDbContext<ForgeDbContext>(options =>
                options.UseSqlite(_connection));

            // 3. Remplacer IClaudeRunner par FakeClaudeRunner
            services.RemoveAll<IClaudeRunner>();
            services.AddScoped<IClaudeRunner>(_ => new FakeClaudeRunner());

            // 3bis. Remplacer IAgentProfileProvider (pas de fichiers agents/ dans le projet de test)
            services.RemoveAll<IAgentProfileProvider>();
            services.AddSingleton<IAgentProfileProvider>(new StubAgentProfileProvider());

            // 4. EnsureCreated — appliqué via un scope de démarrage
            var sp = services.BuildServiceProvider();
            using var scope = sp.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ForgeDbContext>();
            db.Database.EnsureCreated();
        });

        builder.UseEnvironment("Test");
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
            _connection.Dispose();
    }
}
