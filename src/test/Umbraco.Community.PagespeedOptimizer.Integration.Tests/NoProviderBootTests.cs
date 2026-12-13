// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Tests.Common.Testing;
using Umbraco.Cms.Tests.Integration.TestServerTest;
using Umbraco.Community.PagespeedOptimizer.BackOffice.Controllers;
using Umbraco.Community.PagespeedOptimizer.Core.Configuration;
using Umbraco.Community.PagespeedOptimizer.Infrastructure.Persistence;
using Umbraco.Community.PagespeedOptimizer.Infrastructure.Persistence.Providers;

namespace Umbraco.Community.PagespeedOptimizer.Integration.Tests;

/// <summary>
/// Boots Umbraco on SQLite with the package composed in but with every <see cref="IPageSpeedOptimizerDatabaseProvider"/>
/// registration removed, as on a database the package has no provider for. Image optimization is enabled, so the
/// missing provider must be logged as an error. The site must still run, with the media exceptions unavailable.
/// </summary>
/// <remarks>
/// That image URLs then fall back to the global settings is not asserted here: Umbraco's test services register
/// <c>AppCaches.NoCache</c>, so <c>IMediaExceptionCache.GetByImageUrl</c> answers <c>null</c> in every boot test and
/// such an assertion could not fail. It is covered by <c>MediaExceptionCacheTests</c> (an unavailable or pending
/// persistence stores an empty map without querying), <c>OptimizedImageUrlGeneratorTests</c> (no matching exception
/// uses the global defaults) and <c>MediaExceptionMigrationServiceTests</c> (no cache rebuild without a provider).
/// </remarks>
[TestFixture]
[UmbracoTest(Database = UmbracoTestOptions.Database.NewSchemaPerTest)]
internal sealed class NoProviderBootTests : UmbracoTestServerTestBase
{
    private static readonly TimeSpan ReadyTimeout = TimeSpan.FromSeconds(60);

    private CapturingLogger<MediaExceptionMigrationService> migrationLog = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="NoProviderBootTests"/> class.
    /// </summary>
    public NoProviderBootTests()
    {
        // Image optimization defaults to off; with it on, a missing provider is an error instead of a warning. The
        // in-memory configuration is read when the test server is created, in the base class set-up.
        this.InMemoryConfiguration[PageSpeedOptimizerSettings.SectionName + ":ImageOptimization:Enabled"] = "true";
    }

    /// <summary>
    /// Tests that Umbraco still runs, the persistence ends unavailable and the missing provider is logged as an error.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Umbraco_Runs_And_Persistence_Ends_Unavailable_With_An_Error_Logged()
    {
        bool ready = await this.WaitUntilPersistenceReadyAsync();

        Assert.Multiple(() =>
        {
            Assert.That(this.GetRequiredService<IEnumerable<IPageSpeedOptimizerDatabaseProvider>>(), Is.Empty);
            Assert.That(this.GetRequiredService<IOptions<PageSpeedOptimizerSettings>>().Value.ImageOptimization.Enabled, Is.True);
            Assert.That(this.GetRequiredService<IRuntimeState>().Level, Is.EqualTo(RuntimeLevel.Run));
            Assert.That(ready, Is.False);
            Assert.That(this.GetRequiredService<PersistenceState>().Status, Is.EqualTo(PersistenceStatus.Unavailable));
            Assert.That(
                this.migrationLog.Entries.Where(entry => entry.Level == LogLevel.Error).Select(entry => entry.Message),
                Has.Some.Contains("no database provider is registered"));
        });
    }

    /// <summary>
    /// Tests that the management API controller answers 503 with problem details when reading a media exception.
    /// The per-media access check is allowed here: it needs a signed-in backoffice user, and is covered by the unit tests.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Controller_GetByMediaKey_Returns_503()
    {
        await this.WaitUntilPersistenceReadyAsync();

        var controller = ActivatorUtilities.CreateInstance<MediaExceptionManagementApiController>(
            this.Services,
            new AllowAllAuthorizationService());
        controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() };
        using var timeout = new CancellationTokenSource(ReadyTimeout);

        IActionResult result = await controller.GetByMediaKey(Guid.NewGuid(), timeout.Token);

        Assert.That(result, Is.InstanceOf<ObjectResult>());
        var objectResult = (ObjectResult)result;
        Assert.Multiple(() =>
        {
            Assert.That(objectResult.StatusCode, Is.EqualTo(StatusCodes.Status503ServiceUnavailable));
            Assert.That(objectResult.Value, Is.InstanceOf<ProblemDetails>());
            Assert.That((objectResult.Value as ProblemDetails)?.Title, Is.EqualTo("Media exceptions are unavailable"));
        });
    }

    /// <inheritdoc />
    protected override void ConfigureTestServices(IServiceCollection services)
    {
        // Runs after the composers, so this removes the registrations of both provider composers.
        services.RemoveAll<IPageSpeedOptimizerDatabaseProvider>();

        // A fresh logger per test: the fixture instance is shared by its tests, the host is not.
        this.migrationLog = new CapturingLogger<MediaExceptionMigrationService>();
        services.AddSingleton<ILogger<MediaExceptionMigrationService>>(this.migrationLog);
    }

    /// <summary>
    /// Waits until the migration service has set the final persistence status.
    /// </summary>
    /// <returns><c>true</c> when the persistence is available; <c>false</c> when it is unavailable.</returns>
    private async Task<bool> WaitUntilPersistenceReadyAsync()
    {
        using var timeout = new CancellationTokenSource(ReadyTimeout);
        return await this.GetRequiredService<PersistenceState>().WaitUntilReadyAsync(timeout.Token);
    }

    /// <summary>
    /// An authorization service that allows everything, for calling a controller without a signed-in backoffice user.
    /// </summary>
    private sealed class AllowAllAuthorizationService : IAuthorizationService
    {
        /// <inheritdoc />
        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object? resource, IEnumerable<IAuthorizationRequirement> requirements) =>
            Task.FromResult(AuthorizationResult.Success());

        /// <inheritdoc />
        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object? resource, string policyName) =>
            Task.FromResult(AuthorizationResult.Success());
    }
}
