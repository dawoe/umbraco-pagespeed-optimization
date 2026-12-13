// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

namespace Umbraco.Community.PagespeedOptimizer.Infrastructure.Persistence;

/// <summary>
/// The state of the media exception persistence.
/// </summary>
internal enum PersistenceStatus
{
    /// <summary>
    /// The database is not ready yet (startup or the migration is still in progress).
    /// </summary>
    Pending,

    /// <summary>
    /// The media exceptions table is migrated and can be used.
    /// </summary>
    Available,

    /// <summary>
    /// The media exceptions table cannot be used (unknown database provider or a failed migration).
    /// </summary>
    Unavailable,
}
