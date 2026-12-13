// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

namespace Umbraco.Community.PagespeedOptimizer.Core.Services;

/// <summary>
/// Thrown by <see cref="IMediaExceptionService"/> when the media exceptions storage is unavailable, for example because
/// no database provider matches Umbraco's database or the table could not be migrated.
/// </summary>
public sealed class MediaExceptionStorageUnavailableException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="MediaExceptionStorageUnavailableException"/> class.
    /// </summary>
    public MediaExceptionStorageUnavailableException()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="MediaExceptionStorageUnavailableException"/> class.
    /// </summary>
    /// <param name="message">The message that describes the error.</param>
    public MediaExceptionStorageUnavailableException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="MediaExceptionStorageUnavailableException"/> class.
    /// </summary>
    /// <param name="message">The message that describes the error.</param>
    /// <param name="innerException">The exception that is the cause of this exception.</param>
    public MediaExceptionStorageUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
