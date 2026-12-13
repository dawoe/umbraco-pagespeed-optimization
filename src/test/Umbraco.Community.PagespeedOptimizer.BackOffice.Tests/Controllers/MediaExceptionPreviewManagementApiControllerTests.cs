// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Reflection;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Moq;
using Umbraco.Cms.Core.Media;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.Security.Authorization;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Web.Common.Authorization;
using Umbraco.Community.PagespeedOptimizer.BackOffice.Controllers;
using Umbraco.Community.PagespeedOptimizer.BackOffice.Models;
using Umbraco.Community.PagespeedOptimizer.Core.Configuration;

namespace Umbraco.Community.PagespeedOptimizer.BackOffice.Tests.Controllers;

/// <summary>
/// Unit tests for <see cref="MediaExceptionPreviewManagementApiController"/>.
/// </summary>
[TestFixture]
internal sealed class MediaExceptionPreviewManagementApiControllerTests
{
    private Mock<IMediaService> mediaServiceMock = null!;
    private Mock<IImageUrlGenerator> imageUrlGeneratorMock = null!;
    private Mock<IAuthorizationService> authorizationServiceMock = null!;
    private PageSpeedOptimizerSettings settings = null!;
    private List<ImageUrlGenerationOptions> received = null!;
    private Guid mediaKey;

    /// <summary>
    /// Sets up mocks and a media item with a jpg file.
    /// </summary>
    [SetUp]
    public void SetUp()
    {
        this.mediaKey = Guid.NewGuid();
        this.received = [];
        this.settings = new PageSpeedOptimizerSettings
        {
            ImageOptimization = new ImageOptimizationSettings { DefaultImageQuality = 85, ForceWebP = false },
        };

        this.mediaServiceMock = new Mock<IMediaService>();
        this.SetMedia("/media/abc/photo.JPG");

        this.authorizationServiceMock = new Mock<IAuthorizationService>();
        this.authorizationServiceMock
            .Setup(a => a.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object?>(), It.IsAny<string>()))
            .ReturnsAsync(AuthorizationResult.Success());

        this.imageUrlGeneratorMock = new Mock<IImageUrlGenerator>();
        this.imageUrlGeneratorMock.Setup(g => g.SupportedImageFileTypes).Returns(["jpg", "png"]);
        this.imageUrlGeneratorMock
            .Setup(g => g.GetImageUrl(It.IsAny<ImageUrlGenerationOptions>()))
            .Returns((ImageUrlGenerationOptions o) =>
            {
                this.received.Add(o);
                return $"url-{this.received.Count}";
            });
    }

    /// <summary>
    /// Tests that each side uses its own quality and format.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetPreview_Returns_ServedToday_With_Global_Settings_And_WithOverride_With_Query_Values()
    {
        var result = await this.CreateController().GetPreview(this.mediaKey, 40, true, null);

        var response = (MediaExceptionPreviewResponseModel)((OkObjectResult)result).Value!;
        Assert.Multiple(() =>
        {
            Assert.That(response.ServedTodayUrl, Is.EqualTo("url-1"));
            Assert.That(response.WithOverrideUrl, Is.EqualTo("url-2"));
            Assert.That(this.received[0].Quality, Is.EqualTo(85));
            Assert.That(this.received[0].FurtherOptions, Is.EqualTo("format=jpg"));
            Assert.That(this.received[1].Quality, Is.EqualTo(40));
            Assert.That(this.received[1].FurtherOptions, Is.EqualTo("format=webp"));
            Assert.That(this.received.Select(o => o.Width), Is.All.EqualTo(600));
            Assert.That(this.received.Select(o => o.ImageCropMode), Is.All.EqualTo(ImageCropMode.Max));
        });
    }

    /// <summary>
    /// Tests that the query WebP flag does not leak into the served-today side.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetPreview_ServedToday_Ignores_Global_WebP_Off_Even_When_Query_Forces_WebP()
    {
        await this.CreateController().GetPreview(this.mediaKey, 40, true, null);

        Assert.That(this.received[0].FurtherOptions, Is.EqualTo("format=jpg"));
    }

    /// <summary>
    /// Tests that global WebP is reflected in the served-today side.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetPreview_ServedToday_Uses_WebP_When_Global_ForceWebP_Is_On()
    {
        this.settings.ImageOptimization.ForceWebP = true;

        await this.CreateController().GetPreview(this.mediaKey, 40, false, null);

        Assert.That(this.received[0].FurtherOptions, Is.EqualTo("format=webp"));
    }

    /// <summary>
    /// Tests that the width is capped at 2000.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetPreview_Caps_Width_At_2000()
    {
        await this.CreateController().GetPreview(this.mediaKey, 40, false, 5000);

        Assert.That(this.received.Select(o => o.Width), Is.All.EqualTo(2000));
    }

    /// <summary>
    /// Tests that the width defaults to 600.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetPreview_Uses_600_When_Width_Missing()
    {
        await this.CreateController().GetPreview(this.mediaKey, 40, false, null);

        Assert.That(this.received.Select(o => o.Width), Is.All.EqualTo(600));
    }

    /// <summary>
    /// Tests 404 when the media item does not exist.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetPreview_Returns_404_When_Media_Not_Found()
    {
        this.mediaServiceMock.Setup(s => s.GetById(this.mediaKey)).Returns((IMedia?)null);

        Assert.That(await this.CreateController().GetPreview(this.mediaKey, 40, false, null), Is.InstanceOf<NotFoundResult>());
    }

    /// <summary>
    /// Tests 404 when the media item has no file.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetPreview_Returns_404_When_Media_Has_No_File()
    {
        this.SetMedia(null);

        Assert.That(await this.CreateController().GetPreview(this.mediaKey, 40, false, null), Is.InstanceOf<NotFoundResult>());
    }

    /// <summary>
    /// Tests 404 when the file type is not supported.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetPreview_Returns_404_When_File_Type_Not_Supported()
    {
        this.SetMedia("/media/abc/logo.svg");

        Assert.That(await this.CreateController().GetPreview(this.mediaKey, 40, false, null), Is.InstanceOf<NotFoundResult>());
    }

    /// <summary>
    /// Tests that the width is clamped to the stored media width so the preview is never upscaled.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetPreview_Does_Not_Upscale_Beyond_Media_Width()
    {
        this.SetMedia("/media/abc/photo.jpg", "400");

        await this.CreateController().GetPreview(this.mediaKey, 40, false, null);

        Assert.That(this.received.Select(o => o.Width), Is.All.EqualTo(400));
    }

    /// <summary>
    /// Tests that the requested width is kept when the media width is unknown.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetPreview_Uses_Requested_Width_When_Media_Width_Unknown()
    {
        this.SetMedia("/media/abc/photo.jpg", "not-a-number");

        await this.CreateController().GetPreview(this.mediaKey, 40, false, 800);

        Assert.That(this.received.Select(o => o.Width), Is.All.EqualTo(800));
    }

    /// <summary>
    /// Tests 404 for an unsupported file type regardless of extension casing.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetPreview_Returns_404_When_File_Type_Not_Supported_Uppercase()
    {
        this.SetMedia("/media/abc/logo.SVG");

        Assert.That(await this.CreateController().GetPreview(this.mediaKey, 40, false, null), Is.InstanceOf<NotFoundResult>());
    }

    /// <summary>
    /// Tests that the media item is checked against the user's media permissions before anything is read.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetPreview_Authorizes_The_Media_Item_By_Resource()
    {
        var result = await this.CreateController().GetPreview(this.mediaKey, 40, false, null);

        Assert.That(result, Is.InstanceOf<OkObjectResult>());
        this.authorizationServiceMock.Verify(
            a => a.AuthorizeAsync(
                It.IsAny<ClaimsPrincipal>(),
                It.Is<object?>(r => r is MediaPermissionResource && ((MediaPermissionResource)r).MediaKeys.SequenceEqual(new[] { this.mediaKey })),
                AuthorizationPolicies.MediaPermissionByResource),
            Times.Once);
    }

    /// <summary>
    /// Tests 403 when the user may not access the media item; no URLs are built.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetPreview_Returns_403_When_Media_Access_Is_Denied()
    {
        this.authorizationServiceMock
            .Setup(a => a.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object?>(), It.IsAny<string>()))
            .ReturnsAsync(AuthorizationResult.Failed());

        var result = await this.CreateController().GetPreview(this.mediaKey, 40, false, null);

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.InstanceOf<StatusCodeResult>());
            Assert.That(((StatusCodeResult)result).StatusCode, Is.EqualTo(StatusCodes.Status403Forbidden));
            Assert.That(this.received, Is.Empty);
        });
        this.mediaServiceMock.Verify(s => s.GetById(It.IsAny<Guid>()), Times.Never);
    }

    /// <summary>
    /// Tests that the quality query parameter is limited to 1-100 by model validation ([ApiController] answers 400).
    /// A model-binding test would need the full Umbraco management API pipeline, so the attribute is checked instead.
    /// </summary>
    [Test]
    public void GetPreview_Quality_Is_Range_Validated_1_To_100()
    {
        var quality = typeof(MediaExceptionPreviewManagementApiController)
            .GetMethod(nameof(MediaExceptionPreviewManagementApiController.GetPreview))!
            .GetParameters()
            .Single(p => p.Name == "quality");

        var range = quality.GetCustomAttribute<System.ComponentModel.DataAnnotations.RangeAttribute>();

        Assert.That(range, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(range!.Minimum, Is.EqualTo(1));
            Assert.That(range.Maximum, Is.EqualTo(100));
        });
    }

    private MediaExceptionPreviewManagementApiController CreateController()
    {
        var stubGenerator = new Mock<IMediaUrlGenerator>();
        string? outPath;
        stubGenerator
            .Setup(g => g.TryGetMediaPath("Umbraco.ImageCropper", It.IsAny<object?>(), out outPath))
            .Returns((string? _, object? value, out string? p) =>
            {
                p = value as string;
                return p is not null;
            });

        return new MediaExceptionPreviewManagementApiController(
            this.authorizationServiceMock.Object,
            this.mediaServiceMock.Object,
            new MediaUrlGeneratorCollection(() => [stubGenerator.Object]),
            this.imageUrlGeneratorMock.Object,
            Options.Create(this.settings))
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };
    }

    private void SetMedia(string? filePath, string? width = null)
    {
        var propertyType = new Mock<IPropertyType>();
        propertyType.Setup(t => t.PropertyEditorAlias).Returns("Umbraco.ImageCropper");

        var property = new Mock<IProperty>();
        property.Setup(p => p.PropertyType).Returns(propertyType.Object);
        property.Setup(p => p.GetValue(It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<bool>())).Returns(filePath);

        var properties = new Mock<IPropertyCollection>();
        var file = property.Object;
        properties.Setup(p => p.TryGetValue(Umbraco.Cms.Core.Constants.Conventions.Media.File, out file)).Returns(true);

        var media = new Mock<IMedia>();
        media.Setup(m => m.Properties).Returns(properties.Object);
        media.Setup(m => m.GetValue(Umbraco.Cms.Core.Constants.Conventions.Media.Width, It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<bool>())).Returns(width);
        media.Setup(m => m.UpdateDate).Returns(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));

        this.mediaServiceMock.Setup(s => s.GetById(this.mediaKey)).Returns(media.Object);
    }
}
