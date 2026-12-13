// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Reflection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Umbraco.Cms.Api.Management.Controllers;
using Umbraco.Community.PagespeedOptimizer.BackOffice.Controllers;

namespace Umbraco.Community.PagespeedOptimizer.BackOffice.Tests.Controllers;

/// <summary>
/// Guards the OpenAPI document generation for the package's management API controllers.
/// </summary>
[TestFixture]
internal sealed class ControllerOpenApiTests
{
    /// <summary>
    /// Umbraco's <c>BackOfficeSecurityRequirementsTransformer</c> adds the 401 response to every operation, and the 403
    /// response to every operation of a controller that injects <c>IAuthorizationService</c>. Declaring either one
    /// again with <see cref="ProducesResponseTypeAttribute"/> makes it add a duplicate key, and the whole OpenAPI
    /// document then fails to generate.
    /// </summary>
    [Test]
    public void Actions_Do_Not_Declare_401_Or_403_Themselves()
    {
        var offending = typeof(MediaExceptionManagementApiController).Assembly
            .GetTypes()
            .Where(t => typeof(ManagementApiControllerBase).IsAssignableFrom(t) && !t.IsAbstract)
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Where(m => m.GetCustomAttributes<ProducesResponseTypeAttribute>().Any(a =>
                a.StatusCode is StatusCodes.Status401Unauthorized or StatusCodes.Status403Forbidden))
            .Select(m => $"{m.DeclaringType!.Name}.{m.Name}")
            .ToList();

        Assert.That(offending, Is.Empty);
    }
}
