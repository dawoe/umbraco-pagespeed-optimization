// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

namespace Umbraco.Community.PagespeedOptimizer.BackOffice.Models;

/// <summary>
/// Response model holding the two image preview URLs for a media item.
/// </summary>
public sealed class MediaExceptionPreviewResponseModel
{
    /// <summary>
    /// Gets or sets the URL of the image rendered with the global settings, as served today.
    /// </summary>
    public required string ServedTodayUrl { get; set; }

    /// <summary>
    /// Gets or sets the URL of the image rendered with the override values from the query.
    /// </summary>
    public required string WithOverrideUrl { get; set; }
}
