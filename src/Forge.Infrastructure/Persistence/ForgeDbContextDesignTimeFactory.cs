using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;

namespace Forge.Infrastructure.Persistence;

public class ForgeDbContextDesignTimeFactory : IDesignTimeDbContextFactory<ForgeDbContext>
{
    public ForgeDbContext CreateDbContext(string[] args)
    {
        var apiDirectory = Path.Combine(
            Directory.GetCurrentDirectory(), "..", "Forge.Api");
        var basePath = Directory.Exists(apiDirectory)
            ? Path.GetFullPath(apiDirectory)
            : Directory.GetCurrentDirectory();

        var configuration = new ConfigurationBuilder()
            .SetBasePath(basePath)
            .AddJsonFile("appsettings.json", optional: true)
            .AddJsonFile("appsettings.Development.json", optional: true)
            .AddEnvironmentVariables()
            .Build();

        var connectionString = configuration.GetConnectionString("MariaDb");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            connectionString =
                "Server=localhost;Database=forge_design;User=root;Password=;AllowPublicKeyRetrieval=true;";
        }

        var optionsBuilder = new DbContextOptionsBuilder<ForgeDbContext>();
        optionsBuilder.UseMySql(
            connectionString,
            new MariaDbServerVersion(new Version(11, 4, 0)));

        return new ForgeDbContext(optionsBuilder.Options);
    }
}
