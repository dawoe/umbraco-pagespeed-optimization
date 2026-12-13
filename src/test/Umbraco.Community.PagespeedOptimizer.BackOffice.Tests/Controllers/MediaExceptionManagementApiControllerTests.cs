// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Moq;
using Umbraco.Cms.Core.Security.Authorization;
using Umbraco.Cms.Web.Common.Authorization;
using Umbraco.Community.PagespeedOptimizer.BackOffice.Controllers;
using Umbraco.Community.PagespeedOptimizer.BackOffice.Models;
using Umbraco.Community.PagespeedOptimizer.Core.Configuration;
using Umbraco.Community.PagespeedOptimizer.Core.Models;
using Umbraco.Community.PagespeedOptimizer.Core.Services;

namespace Umbraco.Community.PagespeedOptimizer.BackOffice.Tests.Controllers;

/// <summary>
/// Unit tests for <see cref="MediaExceptionManagementApiController"/>.
/// </summary>
[TestFixture]
internal sealed class MediaExceptionManagementApiControllerTests
{
    private Mock<IMediaExceptionService> serviceMock = null!;
    private Mock<IOptions<PageSpeedOptimizerSettings>> settingsMock = null!;
    private Mock<IAuthorizationService> authorizationServiceMock = null!;
    private MediaExceptionManagementApiController controller = null!;

    /// <summary>
    /// Sets up a fresh controller with mocked dependencies before each test; media access is allowed unless a test denies it.
    /// </summary>
    [SetUp]
    public void SetUp()
    {
        this.serviceMock = new Mock<IMediaExceptionService>();
        this.settingsMock = new Mock<IOptions<PageSpeedOptimizerSettings>>();
        this.settingsMock.Setup(s => s.Value).Returns(new PageSpeedOptimizerSettings());
        this.authorizationServiceMock = new Mock<IAuthorizationService>();
        this.authorizationServiceMock
            .Setup(a => a.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object?>(), It.IsAny<string>()))
            .ReturnsAsync(AuthorizationResult.Success());
        this.controller = new MediaExceptionManagementApiController(
            this.authorizationServiceMock.Object,
            this.serviceMock.Object,
            this.settingsMock.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };
    }

    /// <summary>
    /// Tests that every endpoint that touches a media item checks access to that media item's key by resource.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Media_Endpoints_Authorize_The_Media_Item_By_Resource()
    {
        var mediaKey = Guid.NewGuid();
        var id = Guid.NewGuid();
        var existing = new MediaException { Id = id, MediaKey = mediaKey, Quality = 80, ForceWebp = false };
        this.serviceMock.Setup(s => s.GetAsync(id, It.IsAny<CancellationToken>())).ReturnsAsync(existing);
        this.serviceMock.Setup(s => s.GetByMediaKeyAsync(mediaKey, It.IsAny<CancellationToken>())).ReturnsAsync((MediaException?)null);
        this.serviceMock
            .Setup(s => s.CreateAsync(It.IsAny<MediaException>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((MediaException e, CancellationToken _) => e);
        this.serviceMock
            .Setup(s => s.UpdateAsync(It.IsAny<MediaException>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((MediaException e, CancellationToken _) => e);

        await this.controller.CreateMediaException(new CreateMediaExceptionRequestModel { MediaKey = mediaKey, Quality = 70, ForceWebp = false }, CancellationToken.None);
        await this.controller.UpdateMediaException(id, new UpdateMediaExceptionRequestModel { Quality = 60, ForceWebp = true }, CancellationToken.None);
        await this.controller.DeleteMediaException(id, CancellationToken.None);
        await this.controller.GetByMediaKey(mediaKey, CancellationToken.None);

        this.authorizationServiceMock.Verify(
            a => a.AuthorizeAsync(
                It.IsAny<ClaimsPrincipal>(),
                It.Is<object?>(r => r is MediaPermissionResource && ((MediaPermissionResource)r).MediaKeys.SequenceEqual(new[] { mediaKey })),
                AuthorizationPolicies.MediaPermissionByResource),
            Times.Exactly(4));
    }

    /// <summary>
    /// Tests that every media endpoint answers 403 and changes nothing when the user may not access the media item.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Media_Endpoints_Return_403_And_Change_Nothing_When_Media_Access_Is_Denied()
    {
        var mediaKey = Guid.NewGuid();
        var id = Guid.NewGuid();
        var existing = new MediaException { Id = id, MediaKey = mediaKey, Quality = 80, ForceWebp = false };
        this.serviceMock.Setup(s => s.GetAsync(id, It.IsAny<CancellationToken>())).ReturnsAsync(existing);
        this.authorizationServiceMock
            .Setup(a => a.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object?>(), It.IsAny<string>()))
            .ReturnsAsync(AuthorizationResult.Failed());

        var results = new[]
        {
            await this.controller.CreateMediaException(new CreateMediaExceptionRequestModel { MediaKey = mediaKey, Quality = 70, ForceWebp = false }, CancellationToken.None),
            await this.controller.UpdateMediaException(id, new UpdateMediaExceptionRequestModel { Quality = 60, ForceWebp = true }, CancellationToken.None),
            await this.controller.DeleteMediaException(id, CancellationToken.None),
            await this.controller.GetByMediaKey(mediaKey, CancellationToken.None),
        };

        foreach (var result in results)
        {
            Assert.That(result, Is.InstanceOf<StatusCodeResult>());
            Assert.That(((StatusCodeResult)result).StatusCode, Is.EqualTo(StatusCodes.Status403Forbidden));
        }

        this.serviceMock.Verify(s => s.GetByMediaKeyAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
        this.serviceMock.Verify(s => s.CreateAsync(It.IsAny<MediaException>(), It.IsAny<CancellationToken>()), Times.Never);
        this.serviceMock.Verify(s => s.UpdateAsync(It.IsAny<MediaException>(), It.IsAny<CancellationToken>()), Times.Never);
        this.serviceMock.Verify(s => s.DeleteAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// Tests that <see cref="MediaExceptionManagementApiController.CreateMediaException"/> returns 201 Created with the created entity.
    /// </summary>
    [Test]
    public async Task CreateMediaException_Returns_201_With_ResponseModel()
    {
        var mediaKey = Guid.NewGuid();
        var request = new CreateMediaExceptionRequestModel { MediaKey = mediaKey, Quality = 75, ForceWebp = true };

        this.serviceMock
            .Setup(r => r.GetByMediaKeyAsync(mediaKey, It.IsAny<CancellationToken>()))
            .ReturnsAsync((MediaException?)null);

        this.serviceMock
            .Setup(r => r.CreateAsync(It.IsAny<MediaException>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((MediaException e, CancellationToken _) => e);

        var result = await this.controller.CreateMediaException(request, CancellationToken.None);

        var created = result as CreatedResult;
        Assert.That(created, Is.Not.Null);
        Assert.That(created!.StatusCode, Is.EqualTo(201));

        var response = created.Value as MediaExceptionResponseModel;
        Assert.Multiple(() =>
        {
            Assert.That(response, Is.Not.Null);
            Assert.That(response!.MediaKey, Is.EqualTo(mediaKey));
            Assert.That(response.Quality, Is.EqualTo(75));
            Assert.That(response.ForceWebp, Is.True);
        });
    }

    /// <summary>
    /// Tests that <see cref="MediaExceptionManagementApiController.CreateMediaException"/> returns 409 Conflict when a media exception already exists for the given media key.
    /// </summary>
    [Test]
    public async Task CreateMediaException_Returns_409_When_MediaKey_Already_Exists()
    {
        var mediaKey = Guid.NewGuid();
        var request = new CreateMediaExceptionRequestModel { MediaKey = mediaKey, Quality = 75, ForceWebp = true };
        var existing = new MediaException { Id = Guid.NewGuid(), MediaKey = mediaKey, Quality = 75, ForceWebp = true };

        this.serviceMock
            .Setup(r => r.GetByMediaKeyAsync(mediaKey, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existing);

        var result = await this.controller.CreateMediaException(request, CancellationToken.None);

        Assert.That(result, Is.InstanceOf<ConflictResult>());
    }

    /// <summary>
    /// Tests that <see cref="MediaExceptionManagementApiController.UpdateMediaException"/> returns 200 OK with the updated entity when found.
    /// </summary>
    [Test]
    public async Task UpdateMediaException_Returns_200_With_ResponseModel_When_Found()
    {
        var id = Guid.NewGuid();
        var existing = new MediaException { Id = id, MediaKey = Guid.NewGuid(), Quality = 85, ForceWebp = false };
        var request = new UpdateMediaExceptionRequestModel { Quality = 60, ForceWebp = true };

        this.serviceMock.Setup(r => r.GetAsync(id, It.IsAny<CancellationToken>())).ReturnsAsync(existing);
        this.serviceMock
            .Setup(r => r.UpdateAsync(It.IsAny<MediaException>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((MediaException e, CancellationToken _) => e);

        var result = await this.controller.UpdateMediaException(id, request, CancellationToken.None);

        var ok = result as OkObjectResult;
        Assert.That(ok, Is.Not.Null);

        var response = ok!.Value as MediaExceptionResponseModel;
        Assert.Multiple(() =>
        {
            Assert.That(response, Is.Not.Null);
            Assert.That(response!.Id, Is.EqualTo(id));
            Assert.That(response.Quality, Is.EqualTo(60));
            Assert.That(response.ForceWebp, Is.True);
        });
    }

    /// <summary>
    /// Tests that <see cref="MediaExceptionManagementApiController.UpdateMediaException"/> returns 404 when the entity does not exist.
    /// </summary>
    [Test]
    public async Task UpdateMediaException_Returns_404_When_Not_Found()
    {
        this.serviceMock.Setup(r => r.GetAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync((MediaException?)null);

        var result = await this.controller.UpdateMediaException(Guid.NewGuid(), new UpdateMediaExceptionRequestModel { Quality = 80, ForceWebp = false }, CancellationToken.None);

        Assert.That(result, Is.InstanceOf<NotFoundResult>());
    }

    /// <summary>
    /// Tests that <see cref="MediaExceptionManagementApiController.DeleteMediaException"/> returns 200 OK when the entity exists.
    /// </summary>
    [Test]
    public async Task DeleteMediaException_Returns_200_When_Found()
    {
        var id = Guid.NewGuid();
        var existing = new MediaException { Id = id, MediaKey = Guid.NewGuid(), Quality = 85, ForceWebp = false };

        this.serviceMock.Setup(r => r.GetAsync(id, It.IsAny<CancellationToken>())).ReturnsAsync(existing);
        this.serviceMock.Setup(r => r.DeleteAsync(id, It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

        var result = await this.controller.DeleteMediaException(id, CancellationToken.None);

        Assert.That(result, Is.InstanceOf<OkResult>());
    }

    /// <summary>
    /// Tests that <see cref="MediaExceptionManagementApiController.DeleteMediaException"/> returns 404 when the entity does not exist.
    /// </summary>
    [Test]
    public async Task DeleteMediaException_Returns_404_When_Not_Found()
    {
        this.serviceMock.Setup(r => r.GetAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync((MediaException?)null);

        var result = await this.controller.DeleteMediaException(Guid.NewGuid(), CancellationToken.None);

        Assert.That(result, Is.InstanceOf<NotFoundResult>());
    }

    /// <summary>
    /// Tests that <see cref="MediaExceptionManagementApiController.GetByMediaKey"/> returns 200 OK with the response model when a media exception exists for the given media key.
    /// </summary>
    [Test]
    public async Task GetByMediaKey_Returns_200_With_ResponseModel_When_Found()
    {
        var mediaKey = Guid.NewGuid();
        var existing = new MediaException { Id = Guid.NewGuid(), MediaKey = mediaKey, Quality = 80, ForceWebp = true };

        this.serviceMock.Setup(r => r.GetByMediaKeyAsync(mediaKey, It.IsAny<CancellationToken>())).ReturnsAsync(existing);

        var result = await this.controller.GetByMediaKey(mediaKey, CancellationToken.None);

        var ok = result as OkObjectResult;
        Assert.That(ok, Is.Not.Null);

        var response = ok!.Value as MediaExceptionResponseModel;
        Assert.Multiple(() =>
        {
            Assert.That(response, Is.Not.Null);
            Assert.That(response!.Id, Is.EqualTo(existing.Id));
            Assert.That(response.MediaKey, Is.EqualTo(mediaKey));
            Assert.That(response.Quality, Is.EqualTo(80));
            Assert.That(response.ForceWebp, Is.True);
        });
    }

    /// <summary>
    /// Tests that <see cref="MediaExceptionManagementApiController.GetByMediaKey"/> returns 200 OK with a null body when no media exception exists for the given media key.
    /// </summary>
    [Test]
    public async Task GetByMediaKey_Returns_200_With_Null_When_Not_Found()
    {
        this.serviceMock.Setup(r => r.GetByMediaKeyAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync((MediaException?)null);

        var result = await this.controller.GetByMediaKey(Guid.NewGuid(), CancellationToken.None);

        var ok = result as OkObjectResult;
        Assert.That(ok, Is.Not.Null);
        Assert.That(ok!.Value, Is.Null);
    }

    /// <summary>
    /// Tests that <see cref="MediaExceptionManagementApiController.GetDefaultValues"/> returns 200 OK with the values from settings.
    /// </summary>
    [Test]
    public void GetDefaultValues_Returns_200_With_Settings_Values()
    {
        var settings = new PageSpeedOptimizerSettings
        {
            ImageOptimization = new ImageOptimizationSettings { DefaultImageQuality = 70, ForceWebP = true, Enabled = true },
        };
        this.settingsMock.Setup(s => s.Value).Returns(settings);

        var result = this.controller.GetDefaultValues();

        var ok = result as OkObjectResult;
        Assert.That(ok, Is.Not.Null);

        var response = ok!.Value as DefaultValuesResponseModel;
        Assert.Multiple(() =>
        {
            Assert.That(response, Is.Not.Null);
            Assert.That(response!.DefaultImageQuality, Is.EqualTo(70));
            Assert.That(response.ForceWebP, Is.True);
            Assert.That(response.Enabled, Is.True);
        });
    }

    /// <summary>
    /// Tests that every action backed by the service answers 503 with a problem details body while the storage is unavailable.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Actions_Return_503_ProblemDetails_When_Storage_Unavailable()
    {
        var unavailable = new MediaExceptionStorageUnavailableException("unavailable");
        this.serviceMock.Setup(s => s.GetByMediaKeyAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ThrowsAsync(unavailable);
        this.serviceMock.Setup(s => s.GetAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ThrowsAsync(unavailable);

        var results = new[]
        {
            await this.controller.CreateMediaException(new CreateMediaExceptionRequestModel { MediaKey = Guid.NewGuid(), Quality = 75, ForceWebp = false }, CancellationToken.None),
            await this.controller.UpdateMediaException(Guid.NewGuid(), new UpdateMediaExceptionRequestModel { Quality = 75, ForceWebp = false }, CancellationToken.None),
            await this.controller.DeleteMediaException(Guid.NewGuid(), CancellationToken.None),
            await this.controller.GetByMediaKey(Guid.NewGuid(), CancellationToken.None),
        };

        foreach (var result in results)
        {
            var objectResult = result as ObjectResult;
            Assert.That(objectResult, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(objectResult!.StatusCode, Is.EqualTo(503));
                Assert.That(objectResult.Value, Is.TypeOf<ProblemDetails>());
                Assert.That(((ProblemDetails)objectResult.Value!).Title, Is.EqualTo("Media exceptions are unavailable"));
            });
        }
    }

    /// <summary>
    /// Tests that the default values endpoint does not depend on the storage.
    /// </summary>
    [Test]
    public void GetDefaultValues_Is_Unaffected_By_Unavailable_Storage()
    {
        this.serviceMock.Setup(s => s.GetByMediaKeyAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new MediaExceptionStorageUnavailableException());

        var result = this.controller.GetDefaultValues();

        Assert.That(result, Is.TypeOf<OkObjectResult>());
    }
}
