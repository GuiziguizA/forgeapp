namespace Forge.Infrastructure.Tests.Jira;

/// <summary>
/// Sérialise les tests qui démarrent un WireMockServer pour éviter les race conditions
/// sur l'allocation de ports dynamiques sous charge (flakiness préexistante).
/// </summary>
[CollectionDefinition("WireMock", DisableParallelization = true)]
public class WireMockCollection { }
