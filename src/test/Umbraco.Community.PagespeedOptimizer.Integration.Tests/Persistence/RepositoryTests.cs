// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.EntityFrameworkCore;
using Umbraco.Cms.Persistence.EFCore.Scoping;
using Umbraco.Community.PagespeedOptimizer.Core.Models;
using Umbraco.Community.PagespeedOptimizer.Infrastructure.Persistence;
using Umbraco.Community.PagespeedOptimizer.Infrastructure.Persistence.Repositories;

namespace Umbraco.Community.PagespeedOptimizer.Integration.Tests.Persistence;

/// <summary>
/// Tests <see cref="MediaExceptionRepository"/> against a migrated SQLite and SQL Server database.
/// </summary>
internal sealed class RepositoryTests : MediaExceptionDatabaseFixture
{
    private MediaExceptionRepository repository = null!;

    /// <summary>
    /// Initializes a new instance of the <see cref="RepositoryTests"/> class.
    /// </summary>
    /// <param name="database">The database to run on.</param>
    public RepositoryTests(MediaExceptionDatabase database)
        : base(database)
    {
    }

    /// <summary>
    /// Empties the table, so every test starts from the same state, and creates the repository.
    /// </summary>
    /// <returns>A task.</returns>
    [SetUp]
    public async Task SetUpAsync()
    {
        await using (PageSpeedOptimizerDbContext dbContext = this.CreateContext())
        {
            await dbContext.MediaExceptions.ExecuteDeleteAsync();
        }

        this.repository = new MediaExceptionRepository(
            new Lazy<IEFCoreScopeProvider<PageSpeedOptimizerDbContext>>(() => new TestEfCoreScopeProvider(() => this.CreateContext())));
    }

    /// <summary>
    /// Tests that a created media exception can be read back by its id.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Create_Then_Get_By_Id()
    {
        MediaException created = await this.repository.CreateAsync(NewException(70, true));

        MediaException? stored = await this.repository.GetAsync(created.Id);

        Assert.That(stored, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(stored!.Id, Is.EqualTo(created.Id));
            Assert.That(stored.MediaKey, Is.EqualTo(created.MediaKey));
            Assert.That(stored.Quality, Is.EqualTo(70));
            Assert.That(stored.ForceWebp, Is.True);
        });
    }

    /// <summary>
    /// Tests that a media exception is found by its media key, and that an unknown key finds nothing.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Get_By_Media_Key()
    {
        await this.repository.CreateAsync(NewException(50, false));
        MediaException wanted = await this.repository.CreateAsync(NewException(60, true));

        MediaException? found = await this.repository.GetByMediaKeyAsync(wanted.MediaKey);
        MediaException? missing = await this.repository.GetByMediaKeyAsync(Guid.NewGuid());

        Assert.Multiple(() =>
        {
            Assert.That(found?.Id, Is.EqualTo(wanted.Id));
            Assert.That(found?.Quality, Is.EqualTo(60));
            Assert.That(missing, Is.Null);
        });
    }

    /// <summary>
    /// Tests that every media exception is returned.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Get_All()
    {
        MediaException first = await this.repository.CreateAsync(NewException(40, false));
        MediaException second = await this.repository.CreateAsync(NewException(90, true));

        IEnumerable<MediaException> all = await this.repository.GetAllAsync();

        Assert.That(all.Select(x => x.Id), Is.EquivalentTo(new[] { first.Id, second.Id }));
    }

    /// <summary>
    /// Tests that an update stores the new quality and WebP setting.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Update_Changes_Quality_And_ForceWebp()
    {
        MediaException created = await this.repository.CreateAsync(NewException(70, false));

        await this.repository.UpdateAsync(new MediaException
        {
            Id = created.Id,
            MediaKey = created.MediaKey,
            Quality = 30,
            ForceWebp = true,
        });
        MediaException? stored = await this.repository.GetAsync(created.Id);

        Assert.Multiple(() =>
        {
            Assert.That(stored?.MediaKey, Is.EqualTo(created.MediaKey));
            Assert.That(stored?.Quality, Is.EqualTo(30));
            Assert.That(stored?.ForceWebp, Is.True);
        });
    }

    /// <summary>
    /// Tests that deleting removes only the given media exception.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Delete_Removes_Row()
    {
        MediaException kept = await this.repository.CreateAsync(NewException(50, false));
        MediaException deleted = await this.repository.CreateAsync(NewException(60, true));

        await this.repository.DeleteAsync(deleted.Id);
        MediaException? deletedAfter = await this.repository.GetAsync(deleted.Id);
        MediaException? keptAfter = await this.repository.GetAsync(kept.Id);

        Assert.Multiple(() =>
        {
            Assert.That(deletedAfter, Is.Null);
            Assert.That(keptAfter, Is.Not.Null);
        });
    }

    /// <summary>
    /// Tests that deleting an unknown id neither throws nor removes anything.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Delete_Unknown_Id_Does_Nothing()
    {
        MediaException kept = await this.repository.CreateAsync(NewException(50, false));

        Assert.That(async () => await this.repository.DeleteAsync(Guid.NewGuid()), Throws.Nothing);

        IEnumerable<MediaException> all = await this.repository.GetAllAsync();
        Assert.That(all.Select(x => x.Id), Is.EqualTo(new[] { kept.Id }));
    }

    private static MediaException NewException(int quality, bool forceWebp) =>
        new() { Id = Guid.NewGuid(), MediaKey = Guid.NewGuid(), Quality = quality, ForceWebp = forceWebp };
}
