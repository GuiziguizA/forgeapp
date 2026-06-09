using Forge.Application.Interfaces;
using Forge.Application.Services;
using Forge.Infrastructure.Agents;
using Forge.Infrastructure.Claude;
using Forge.Infrastructure.Jira;
using Forge.Infrastructure.Persistence;
using Forge.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Forge.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        // EF Core — ADR-002
        var connectionString = configuration.GetConnectionString("MariaDb")
            ?? throw new InvalidOperationException("Missing connection string 'MariaDb'.");

        services.AddDbContext<ForgeDbContext>(options =>
            options.UseMySql(connectionString, ServerVersion.AutoDetect(connectionString)));

        // Repositories
        services.AddScoped<ISessionRepository, SessionRepository>();
        services.AddScoped<IMessageRepository, MessageRepository>();
        services.AddScoped<ISpecVersionRepository, SpecVersionRepository>();
        services.AddScoped<IJiraExportRepository, JiraExportRepository>();
        services.AddScoped<ISpecProposalRepository, SpecProposalRepository>();

        // Application services — SpecOperationApplier est pur, sans dépendance d'infrastructure
        services.AddScoped<SpecOperationApplier>();

        // Claude runner — ADR-001, ADR-004, ADR-005
        services.Configure<ClaudeOptions>(configuration.GetSection("Claude"));
        services.AddScoped<IClaudeRunner, ClaudeProcessRunner>();

        // Profils d'agent — Bloc A : chargés depuis agents/*.md, immuables → Singleton
        services.Configure<AgentOptions>(configuration.GetSection("Agents"));
        services.AddSingleton<IAgentProfileProvider, FileAgentProfileProvider>();

        // Jira MCP client — ADR-007 résolu : Fake en dev/tests sans credentials, Real en prod.
        // Bascule via Jira:Mode = "Fake" (défaut) ou "Real".
        services.Configure<JiraOptions>(configuration.GetSection("Jira"));
        var jiraMode = configuration.GetValue<string>("Jira:Mode") ?? "Fake";

        if (string.Equals(jiraMode, "Real", StringComparison.OrdinalIgnoreCase))
        {
            services.AddHttpClient<IJiraMcpClient, RealJiraMcpClient>((sp, client) =>
            {
                var opts = sp.GetRequiredService<IOptions<JiraOptions>>().Value;
                if (string.IsNullOrWhiteSpace(opts.ApiToken))
                    throw new InvalidOperationException(
                        "Jira:ApiToken (ATLASSIAN_API_TOKEN) is required when Jira:Mode=Real.");
                client.BaseAddress = new Uri(opts.McpUrl);
                client.Timeout = TimeSpan.FromSeconds(opts.TimeoutSeconds);
                client.DefaultRequestHeaders.Authorization =
                    new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", opts.ApiToken);
                client.DefaultRequestHeaders.Accept.Add(
                    new System.Net.Http.Headers.MediaTypeWithQualityHeaderValue("application/json"));
            });
        }
        else
        {
            services.AddScoped<IJiraMcpClient, FakeJiraMcpClient>();
        }

        // Application services
        services.AddScoped<ClaudeStreamService>();

        return services;
    }
}
