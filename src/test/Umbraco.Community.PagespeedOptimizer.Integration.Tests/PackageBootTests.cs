// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Tests.Common.Testing;
using Umbraco.Cms.Tests.Integration.TestServerTest;
using Umbraco.Community.PagespeedOptimizer.Core.Models;
using Umbraco.Community.PagespeedOptimizer.Core.Services;
using Umbraco.Community.PagespeedOptimizer.Infrastructure.Persistence;

namespace Umbraco.Community.PagespeedOptimizer.Integration.Tests;

/// <summary>
/// Smoke tests that boot Umbraco on SQLite with the package and both database provider composers composed in. Umbraco's
/// test server base runs the discovered composers (the plain integration test base does not) and starts the hosted
/// services, so the real <see cref="MediaExceptionMigrationService"/> migrates the media exceptions table in Umbraco's
/// own test database.
/// </summary>
/// <remarks>
/// The cache rebuild after the migration is not asserted here: Umbraco's test services register <c>AppCaches.NoCache</c>,
/// so the media exception cache stores nothing in a boot test. <c>MediaExceptionMigrationServiceTests</c> covers that
/// the cache is resolved and rebuilt only after a successful migration.
/// </remarks>
[TestFixture]
[UmbracoTest(Database = UmbracoTestOptions.Database.NewSchemaPerTest)]
internal sealed class PackageBootTests : UmbracoTestServerTestBase
{
    private static readonly TimeSpan ReadyTimeout = TimeSpan.FromSeconds(60);

    private CapturingLogger<MediaExceptionMigrationService> migrationLog = new();

    /// <summary>
    /// Tests that Umbraco boots to the run level and the package and provider composers were discovered and composed.
    /// </summary>
    [Test]
    public void Umbraco_Boots_With_Package_And_Both_Provider_Composers()
    {
        var runtimeState = this.GetRequiredService<IRuntimeState>();
        var composerNames = this.GetRequiredService<TypeLoader>()
            .GetTypes<IComposer>()
            .Select(type => type.FullName)
            .ToList();

        Assert.Multiple(() =>
        {
            Assert.That(runtimeState.Level, Is.EqualTo(RuntimeLevel.Run));
            Assert.That(composerNames, Does.Contain("Umbraco.Community.PagespeedOptimizer.Infrastructure.InfrastructureComposer"));
            Assert.That(composerNames, Does.Contain("Umbraco.Community.PagespeedOptimizer.Persistence.Sqlite.SqlitePersistenceComposer"));
            Assert.That(composerNames, Does.Contain("Umbraco.Community.PagespeedOptimizer.Persistence.SqlServer.SqlServerPersistenceComposer"));
        });
    }

    /// <summary>
    /// Tests that the migration service makes the persistence available on Umbraco's SQLite database and that a media
    /// exception written through the service, in a real Umbraco EF Core scope, can be read back by its media key.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Persistence_Becomes_Available_And_Service_Round_Trips()
    {
        var persistenceState = this.GetRequiredService<PersistenceState>();
        using var timeout = new CancellationTokenSource(ReadyTimeout);

        bool ready = await persistenceState.WaitUntilReadyAsync(timeout.Token);

        Assert.Multiple(() =>
        {
            Assert.That(ready, Is.True, () => string.Join(Environment.NewLine, this.migrationLog.Entries.Select(entry => entry.Exception?.ToString())));
            Assert.That(persistenceState.Status, Is.EqualTo(PersistenceStatus.Available));
            Assert.That(
                this.migrationLog.Entries.Select(entry => (entry.Level, entry.Message)),
                Has.Some.EqualTo((LogLevel.Information, "Page Speed Optimizer: media exceptions table is ready.")));
        });

        var service = this.GetRequiredService<IMediaExceptionService>();
        var mediaKey = Guid.NewGuid();
        var entity = new MediaException { Id = Guid.NewGuid(), MediaKey = mediaKey, Quality = 42, ForceWebp = true };

        await service.CreateAsync(entity, timeout.Token);
        MediaException? stored = await service.GetByMediaKeyAsync(mediaKey, timeout.Token);

        Assert.That(stored, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(stored!.Id, Is.EqualTo(entity.Id));
            Assert.That(stored.MediaKey, Is.EqualTo(mediaKey));
            Assert.That(stored.Quality, Is.EqualTo(42));
            Assert.That(stored.ForceWebp, Is.True);
        });
    }

    /// <inheritdoc />
    protected override void ConfigureTestServices(IServiceCollection services)
    {
        // A fresh logger per test: the fixture instance is shared by its tests, the host is not.
        this.migrationLog = new CapturingLogger<MediaExceptionMigrationService>();
        services.AddSingleton<ILogger<MediaExceptionMigrationService>>(this.migrationLog);
    }
}
