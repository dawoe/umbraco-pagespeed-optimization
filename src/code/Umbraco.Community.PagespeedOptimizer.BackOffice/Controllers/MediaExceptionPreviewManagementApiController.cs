// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Umbraco.Cms.Api.Common.Attributes;
using Umbraco.Cms.Api.Management.Controllers;
using Umbraco.Cms.Core.Media;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.Security.Authorization;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Web.Common.Authorization;
using Umbraco.Cms.Web.Common.Routing;
using Umbraco.Community.PagespeedOptimizer.BackOffice.Models;
using Umbraco.Community.PagespeedOptimizer.Core.Configuration;
using Umbraco.Extensions;

namespace Umbraco.Community.PagespeedOptimizer.BackOffice.Controllers;

/// <summary>
/// Management API controller that returns the two preview image URLs (served today and with override) for a media item.
/// </summary>
[ApiController]
[BackOfficeRoute("pagespeed-optimizer/v{version:apiVersion}/media-exception")]
[Authorize(Policy = AuthorizationPolicies.SectionAccessMedia)]
[MapToApi(Constants.ApiName)]
[ApiExplorerSettings(GroupName = "Page Speed Optimizer")]
public sealed class MediaExceptionPreviewManagementApiController : ManagementApiControllerBase
{
    private const int DefaultWidth = 600;
    private const int MaxWidth = 2000;

    private readonly IAuthorizationService authorizationService;
    private readonly IMediaService mediaService;
    private readonly MediaUrlGeneratorCollection mediaUrlGenerators;
    private readonly IImageUrlGenerator imageUrlGenerator;
    private readonly IOptions<PageSpeedOptimizerSettings> settings;

    /// <summary>
    /// Initializes a new instance of the <see cref="MediaExceptionPreviewManagementApiController"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service used to check access to the media item.</param>
    /// <param name="mediaService">The media service.</param>
    /// <param name="mediaUrlGenerators">The media URL generators used to resolve the media file path.</param>
    /// <param name="imageUrlGenerator">The image URL generator.</param>
    /// <param name="settings">The page speed optimizer settings.</param>
    public MediaExceptionPreviewManagementApiController(
        IAuthorizationService authorizationService,
        IMediaService mediaService,
        MediaUrlGeneratorCollection mediaUrlGenerators,
        IImageUrlGenerator imageUrlGenerator,
        IOptions<PageSpeedOptimizerSettings> settings)
    {
        this.authorizationService = authorizationService;
        this.mediaService = mediaService;
        this.mediaUrlGenerators = mediaUrlGenerators;
        this.imageUrlGenerator = imageUrlGenerator;
        this.settings = settings;
    }

    /// <summary>
    /// Gets the image URL as served today (global settings) and as it would be served with the given override values.
    /// </summary>
    /// <param name="mediaKey">The Umbraco media item key.</param>
    /// <param name="quality">The override quality (1-100).</param>
    /// <param name="forceWebp">Whether the override forces WebP.</param>
    /// <param name="width">The preview width in pixels (default 600, capped at 2000).</param>
    /// <returns>
    /// The two preview URLs; 403 Forbidden when the user may not access the media item; or 404 Not Found when the media
    /// item does not exist, has no file, or is not a supported image type.
    /// </returns>
    [HttpGet("preview/{mediaKey:guid}")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [ProducesResponseType(typeof(MediaExceptionPreviewResponseModel), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPreview(Guid mediaKey, [FromQuery, Range(1, 100)] int quality, [FromQuery] bool forceWebp, [FromQuery] int? width)
    {
        // Same per-item check as Umbraco's own media management endpoints (on top of the media section policy).
        var authorizationResult = await this.authorizationService.AuthorizeResourceAsync(
            this.User,
            MediaPermissionResource.WithKeys(mediaKey),
            AuthorizationPolicies.MediaPermissionByResource);
        if (!authorizationResult.Succeeded)
        {
            return this.Forbidden();
        }

        var media = this.mediaService.GetById(mediaKey);
        if (media is null
            || !media.TryGetMediaPath(Umbraco.Cms.Core.Constants.Conventions.Media.File, this.mediaUrlGenerators, out var path)
            || string.IsNullOrWhiteSpace(path))
        {
            return this.NotFound();
        }

        var extension = Path.GetExtension(path).TrimStart('.').ToLowerInvariant();
        if (!this.imageUrlGenerator.SupportedImageFileTypes.Contains(extension, StringComparer.OrdinalIgnoreCase))
        {
            return this.NotFound();
        }

        var imageSettings = this.settings.Value.ImageOptimization;
        var previewWidth = Math.Clamp(width ?? DefaultWidth, 1, MaxWidth);

        // ImageCropMode.Max still enlarges small sources, so never ask for more than the stored width.
        if (int.TryParse(
                media.GetValue(Umbraco.Cms.Core.Constants.Conventions.Media.Width)?.ToString(),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var mediaWidth)
            && mediaWidth > 0)
        {
            previewWidth = Math.Min(previewWidth, mediaWidth);
        }

        var cacheBuster = media.UpdateDate.Ticks.ToString(CultureInfo.InvariantCulture);

        string BuildUrl(int urlQuality, bool webp) =>
            this.imageUrlGenerator.GetImageUrl(new ImageUrlGenerationOptions(path)
            {
                Width = previewWidth,
                ImageCropMode = ImageCropMode.Max,
                Quality = urlQuality,
                CacheBusterValue = cacheBuster,
                FurtherOptions = webp ? "format=webp" : $"format={extension}",
            }) ?? string.Empty;

        return this.Ok(new MediaExceptionPreviewResponseModel
        {
            ServedTodayUrl = BuildUrl(imageSettings.DefaultImageQuality, imageSettings.ForceWebP),
            WithOverrideUrl = BuildUrl(quality, forceWebp),
        });
    }
}
