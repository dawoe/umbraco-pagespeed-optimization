// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Persistence.EFCore.Scoping;
using Umbraco.Community.PagespeedOptimizer.Core.Repositories;
using Umbraco.Community.PagespeedOptimizer.Infrastructure.Persistence;
using Umbraco.Community.PagespeedOptimizer.Infrastructure.Persistence.Repositories;

namespace Umbraco.Community.PagespeedOptimizer.Infrastructure.Tests.Persistence.Repositories;

/// <summary>
/// Unit tests for <see cref="MediaExceptionRepository"/>. Its queries run against real databases in the integration
/// tests; this covers how it is constructed.
/// </summary>
[TestFixture]
internal sealed class MediaExceptionRepositoryTests
{
    /// <summary>
    /// Tests that resolving the repository, as anything at startup that needs the cache or the image URL generator does,
    /// does not resolve the EF Core scope provider. That provider reaches Umbraco's pooled DbContext factory, which fixes
    /// its options when first resolved; on a fresh install there is no connection string yet.
    /// </summary>
    [Test]
    public void Resolving_The_Repository_Does_Not_Resolve_The_Scope_Provider()
    {
        int scopeProviderResolutions = 0;
        var services = new ServiceCollection();

        // As Umbraco registers it (UmbracoBuilder.AddLazySupport).
        services.Replace(ServiceDescriptor.Transient(typeof(Lazy<>), typeof(LazyResolve<>)));
        services.AddSingleton(_ =>
        {
            scopeProviderResolutions++;
            return Mock.Of<IEFCoreScopeProvider<PageSpeedOptimizerDbContext>>();
        });
        services.AddSingleton<IMediaExceptionRepository, MediaExceptionRepository>();
        using ServiceProvider serviceProvider = services.BuildServiceProvider();

        IMediaExceptionRepository repository = serviceProvider.GetRequiredService<IMediaExceptionRepository>();

        Assert.Multiple(() =>
        {
            Assert.That(repository, Is.InstanceOf<MediaExceptionRepository>());
            Assert.That(scopeProviderResolutions, Is.Zero);
        });
    }
}
