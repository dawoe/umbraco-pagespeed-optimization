// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.EntityFrameworkCore;
using Umbraco.Cms.Persistence.EFCore.Scoping;
using Umbraco.Community.PagespeedOptimizer.Core.Models;
using Umbraco.Community.PagespeedOptimizer.Core.Repositories;

namespace Umbraco.Community.PagespeedOptimizer.Infrastructure.Persistence.Repositories;

/// <summary>
/// EF Core implementation of <see cref="IMediaExceptionRepository"/>.
/// </summary>
internal sealed class MediaExceptionRepository : IMediaExceptionRepository
{
    private readonly Lazy<IEFCoreScopeProvider<PageSpeedOptimizerDbContext>> lazyScopeProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="MediaExceptionRepository"/> class.
    /// </summary>
    /// <param name="scopeProvider">
    /// The EF Core scope provider, resolved on first use. It reaches Umbraco's pooled DbContext factory, which fixes its
    /// options when first resolved; constructing this repository at startup (through the cache or the image URL
    /// generator) must not do that before a fresh install has written the connection string.
    /// </param>
    public MediaExceptionRepository(Lazy<IEFCoreScopeProvider<PageSpeedOptimizerDbContext>> scopeProvider)
        => this.lazyScopeProvider = scopeProvider;

    private IEFCoreScopeProvider<PageSpeedOptimizerDbContext> ScopeProvider => this.lazyScopeProvider.Value;

    /// <inheritdoc />
    public async Task<MediaException?> GetAsync(Guid id, CancellationToken ct = default)
    {
        using var scope = this.ScopeProvider.CreateScope();

        var result = await scope.ExecuteWithContextAsync(
            async (PageSpeedOptimizerDbContext db) => await db.MediaExceptions.FindAsync([id], ct));

        scope.Complete();

        return result;
    }

    /// <inheritdoc />
    public async Task<IEnumerable<MediaException>> GetAllAsync(CancellationToken ct = default)
    {
        using var scope = this.ScopeProvider.CreateScope();

        var result = await scope.ExecuteWithContextAsync(
            async db => await db.MediaExceptions.ToListAsync(ct));

        scope.Complete();

        return result;
    }

    /// <inheritdoc />
    public async Task<MediaException> CreateAsync(MediaException entity, CancellationToken ct = default)
    {
        using var scope = this.ScopeProvider.CreateScope();

        var result = await scope.ExecuteWithContextAsync(async (PageSpeedOptimizerDbContext db) =>
        {
            db.MediaExceptions.Add(entity);
            await db.SaveChangesAsync(ct);
            return entity;
        });

        scope.Complete();

        return result;
    }

    /// <inheritdoc />
    public async Task<MediaException> UpdateAsync(MediaException entity, CancellationToken ct = default)
    {
        using var scope = this.ScopeProvider.CreateScope();

        var result = await scope.ExecuteWithContextAsync(async (PageSpeedOptimizerDbContext db) =>
        {
            db.MediaExceptions.Update(entity);
            await db.SaveChangesAsync(ct);
            return entity;
        });

        scope.Complete();

        return result;
    }

    /// <inheritdoc />
    public async Task<MediaException?> GetByMediaKeyAsync(Guid mediaKey, CancellationToken ct = default)
    {
        using var scope = this.ScopeProvider.CreateScope();

        var result = await scope.ExecuteWithContextAsync(
            async db => await db.MediaExceptions.FirstOrDefaultAsync(x => x.MediaKey == mediaKey, ct));

        scope.Complete();

        return result;
    }

    /// <inheritdoc />
    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        using var scope = this.ScopeProvider.CreateScope();

        await scope.ExecuteWithContextAsync<Task>(async (PageSpeedOptimizerDbContext db) =>
        {
            var entity = await db.MediaExceptions.FindAsync([id], ct);

            if (entity is not null)
            {
                db.MediaExceptions.Remove(entity);
                await db.SaveChangesAsync(ct);
            }
        });

        scope.Complete();
    }
}
