// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

namespace Umbraco.Community.PagespeedOptimizer.Infrastructure.Persistence.Providers;

/// <summary>
/// Picks the <see cref="IPageSpeedOptimizerDatabaseProvider"/> for Umbraco's database provider name.
/// </summary>
/// <param name="providers">The registered providers, in registration order.</param>
internal sealed class DatabaseProviderSelector(IEnumerable<IPageSpeedOptimizerDatabaseProvider> providers)
{
    private readonly IPageSpeedOptimizerDatabaseProvider[] providers = [.. providers];

    /// <summary>
    /// Selects the provider for a provider name. The match ignores case; with several matches the last registered
    /// wins, so a custom provider registered after the built-in one replaces it.
    /// </summary>
    /// <param name="providerName">The name of Umbraco's database provider.</param>
    /// <returns>The provider, or <c>null</c> when none serves the name.</returns>
    public IPageSpeedOptimizerDatabaseProvider? Select(string? providerName)
    {
        if (string.IsNullOrEmpty(providerName))
        {
            return null;
        }

        return this.providers.LastOrDefault(p => string.Equals(p.ProviderName, providerName, StringComparison.OrdinalIgnoreCase));
    }
}
