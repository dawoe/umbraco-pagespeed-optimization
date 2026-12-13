// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Umbraco.Cms.Api.Common.Attributes;
using Umbraco.Cms.Api.Management.Controllers;
using Umbraco.Cms.Core.Security.Authorization;
using Umbraco.Cms.Web.Common.Authorization;
using Umbraco.Cms.Web.Common.Routing;
using Umbraco.Community.PagespeedOptimizer.BackOffice.Models;
using Umbraco.Community.PagespeedOptimizer.Core.Configuration;
using Umbraco.Community.PagespeedOptimizer.Core.Models;
using Umbraco.Community.PagespeedOptimizer.Core.Services;
using Umbraco.Extensions;

namespace Umbraco.Community.PagespeedOptimizer.BackOffice.Controllers;

/// <summary>
/// Management API controller for creating, updating, and deleting media exceptions, and for reading global image optimization defaults.
/// </summary>
[ApiController]
[BackOfficeRoute("pagespeed-optimizer/v{version:apiVersion}/media-exception")]
[Authorize(Policy = AuthorizationPolicies.SectionAccessMedia)]
[MapToApi(Constants.ApiName)]
[ApiExplorerSettings(GroupName = "Page Speed Optimizer")]
public sealed class MediaExceptionManagementApiController : ManagementApiControllerBase
{
    private readonly IAuthorizationService authorizationService;
    private readonly IMediaExceptionService service;
    private readonly IOptions<PageSpeedOptimizerSettings> settings;

    /// <summary>
    /// Initializes a new instance of the <see cref="MediaExceptionManagementApiController"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service used to check access to the media item.</param>
    /// <param name="service">The media exception service.</param>
    /// <param name="settings">The page speed optimizer settings.</param>
    public MediaExceptionManagementApiController(
        IAuthorizationService authorizationService,
        IMediaExceptionService service,
        IOptions<PageSpeedOptimizerSettings> settings)
    {
        this.authorizationService = authorizationService;
        this.service = service;
        this.settings = settings;
    }

    /// <summary>
    /// Creates a new media exception.
    /// </summary>
    /// <param name="request">The create request.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The created media exception with a 201 Created response, 403 Forbidden if the user may not access the media item, 409 Conflict if an exception already exists for the given media key, or 503 if the storage is unavailable.</returns>
    [HttpPost]
    [ProducesResponseType(typeof(MediaExceptionResponseModel), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> CreateMediaException([FromBody] CreateMediaExceptionRequestModel request, CancellationToken ct)
    {
        if (!await this.CanAccessMediaAsync(request.MediaKey))
        {
            return this.Forbidden();
        }

        try
        {
            var existing = await this.service.GetByMediaKeyAsync(request.MediaKey, ct);
            if (existing is not null)
            {
                return this.Conflict();
            }

            var entity = new MediaException
            {
                Id = Guid.NewGuid(),
                MediaKey = request.MediaKey,
                Quality = request.Quality,
                ForceWebp = request.ForceWebp,
            };

            var created = await this.service.CreateAsync(entity, ct);
            return this.Created($"/media-exception/{created.Id}", MapToResponseModel(created));
        }
        catch (MediaExceptionStorageUnavailableException)
        {
            return this.StorageUnavailable();
        }
    }

    /// <summary>
    /// Updates an existing media exception.
    /// </summary>
    /// <param name="id">The unique identifier of the media exception.</param>
    /// <param name="request">The update request.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The updated media exception, 403 Forbidden if the user may not access its media item, or 404 Not Found if no exception exists for the given identifier.</returns>
    [HttpPut("{id:guid}")]
    [ProducesResponseType(typeof(MediaExceptionResponseModel), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> UpdateMediaException(Guid id, [FromBody] UpdateMediaExceptionRequestModel request, CancellationToken ct)
    {
        try
        {
            var existing = await this.service.GetAsync(id, ct);
            if (existing is null)
            {
                return this.NotFound();
            }

            if (!await this.CanAccessMediaAsync(existing.MediaKey))
            {
                return this.Forbidden();
            }

            existing.Quality = request.Quality;
            existing.ForceWebp = request.ForceWebp;

            var updated = await this.service.UpdateAsync(existing, ct);
            return this.Ok(MapToResponseModel(updated));
        }
        catch (MediaExceptionStorageUnavailableException)
        {
            return this.StorageUnavailable();
        }
    }

    /// <summary>
    /// Deletes a media exception.
    /// </summary>
    /// <param name="id">The unique identifier of the media exception to delete.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>200 OK if deleted, 403 Forbidden if the user may not access its media item, or 404 Not Found if no exception exists for the given identifier.</returns>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> DeleteMediaException(Guid id, CancellationToken ct)
    {
        try
        {
            var existing = await this.service.GetAsync(id, ct);
            if (existing is null)
            {
                return this.NotFound();
            }

            if (!await this.CanAccessMediaAsync(existing.MediaKey))
            {
                return this.Forbidden();
            }

            await this.service.DeleteAsync(id, ct);
            return this.Ok();
        }
        catch (MediaExceptionStorageUnavailableException)
        {
            return this.StorageUnavailable();
        }
    }

    /// <summary>
    /// Gets a media exception by its media key.
    /// </summary>
    /// <param name="mediaKey">The Umbraco media item key.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The media exception, 200 OK with a <see langword="null"/> body if no exception exists for the given media key, or 403 Forbidden if the user may not access the media item.</returns>
    /// <remarks>Returns 200 with a null body rather than 404: most media items have no override, so this is the expected steady state rather than an error condition.</remarks>
    [HttpGet("by-media-key/{mediaKey:guid}")]
    [ProducesResponseType(typeof(MediaExceptionResponseModel), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GetByMediaKey(Guid mediaKey, CancellationToken ct)
    {
        if (!await this.CanAccessMediaAsync(mediaKey))
        {
            return this.Forbidden();
        }

        try
        {
            var existing = await this.service.GetByMediaKeyAsync(mediaKey, ct);
            return this.Ok(existing is null ? null : MapToResponseModel(existing));
        }
        catch (MediaExceptionStorageUnavailableException)
        {
            return this.StorageUnavailable();
        }
    }

    /// <summary>
    /// Gets the default image quality and ForceWebP values from global application settings.
    /// </summary>
    /// <returns>The default values from <see cref="ImageOptimizationSettings"/>.</returns>
    [HttpGet("default-values")]
    [ProducesResponseType(typeof(DefaultValuesResponseModel), StatusCodes.Status200OK)]
    public IActionResult GetDefaultValues()
    {
        var imageSettings = this.settings.Value.ImageOptimization;
        return this.Ok(new DefaultValuesResponseModel
        {
            DefaultImageQuality = imageSettings.DefaultImageQuality,
            ForceWebP = imageSettings.ForceWebP,
            Enabled = imageSettings.Enabled,
        });
    }

    /// <summary>
    /// Checks that the current user may access the media item, the same per-item check Umbraco's own media management
    /// endpoints make on top of the media section policy.
    /// </summary>
    /// <param name="mediaKey">The media item key.</param>
    /// <returns><see langword="true"/> when access is allowed.</returns>
    private async Task<bool> CanAccessMediaAsync(Guid mediaKey)
    {
        var result = await this.authorizationService.AuthorizeResourceAsync(
            this.User,
            MediaPermissionResource.WithKeys(mediaKey),
            AuthorizationPolicies.MediaPermissionByResource);
        return result.Succeeded;
    }

    /// <summary>
    /// Builds the 503 response returned while the media exceptions storage is unavailable.
    /// </summary>
    private ObjectResult StorageUnavailable() =>
        this.StatusCode(
            StatusCodes.Status503ServiceUnavailable,
            new ProblemDetails
            {
                Title = "Media exceptions are unavailable",
                Detail = "The Page Speed Optimizer could not prepare its database table. See the log for details.",
            });

    /// <summary>
    /// Maps a <see cref="MediaException"/> entity to a <see cref="MediaExceptionResponseModel"/>.
    /// </summary>
    private static MediaExceptionResponseModel MapToResponseModel(MediaException entity) =>
        new()
        {
            Id = entity.Id,
            MediaKey = entity.MediaKey,
            Quality = entity.Quality,
            ForceWebp = entity.ForceWebp,
        };
}
