using Forge.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Forge.Infrastructure.Tests;

/// <summary>
/// Crée un ForgeDbContext sur une connexion SQLite :memory: maintenue ouverte.
/// La connexion ouverte = base en mémoire vivante pendant toute la durée du test.
/// Deux contextes sur la même connexion partagent la même base (simule un "redémarrage logique").
/// </summary>
public sealed class TestDbContextFactory : IDisposable
{
    private readonly SqliteConnection _connection;

    public TestDbContextFactory()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        // EnsureCreated applique le modèle EF (pas les migrations Pomelo — incompatibles SQLite).
        using var ctx = CreateContext();
        ctx.Database.EnsureCreated();
    }

    public ForgeDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ForgeDbContext>()
            .UseSqlite(_connection)
            .Options;

        return new ForgeDbContext(options);
    }

    public void Dispose() => _connection.Dispose();
}
