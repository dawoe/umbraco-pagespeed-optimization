// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Moq;
using Umbraco.Community.PagespeedOptimizer.Infrastructure.Persistence.Providers;

namespace Umbraco.Community.PagespeedOptimizer.Infrastructure.Tests.Persistence.Providers;

/// <summary>
/// Unit tests for <see cref="DatabaseProviderSelector"/>.
/// </summary>
[TestFixture]
internal sealed class DatabaseProviderSelectorTests
{
    private static IPageSpeedOptimizerDatabaseProvider CreateProvider(string name)
    {
        var provider = new Mock<IPageSpeedOptimizerDatabaseProvider>();
        provider.SetupGet(p => p.ProviderName).Returns(name);
        return provider.Object;
    }

    /// <summary>
    /// A provider is matched by name, ignoring case.
    /// </summary>
    [Test]
    public void Select_Returns_Provider_Matching_Name_Case_Insensitive()
    {
        var sqlite = CreateProvider("Microsoft.Data.Sqlite");
        var sqlServer = CreateProvider("Microsoft.Data.SqlClient");
        var selector = new DatabaseProviderSelector([sqlite, sqlServer]);

        Assert.That(selector.Select("microsoft.data.sqlclient"), Is.SameAs(sqlServer));
    }

    /// <summary>
    /// An unknown name selects nothing.
    /// </summary>
    [Test]
    public void Select_Returns_Null_For_Unknown_Name()
    {
        var selector = new DatabaseProviderSelector([CreateProvider("Microsoft.Data.Sqlite")]);

        Assert.That(selector.Select("Npgsql"), Is.Null);
    }

    /// <summary>
    /// A null or empty name selects nothing.
    /// </summary>
    [Test]
    public void Select_Returns_Null_For_Null_Or_Empty()
    {
        var selector = new DatabaseProviderSelector([CreateProvider("Microsoft.Data.Sqlite")]);

        Assert.Multiple(() =>
        {
            Assert.That(selector.Select(null), Is.Null);
            Assert.That(selector.Select(string.Empty), Is.Null);
        });
    }

    /// <summary>
    /// With colliding names the last registered provider wins.
    /// </summary>
    [Test]
    public void Select_Returns_Last_Registered_When_Names_Collide()
    {
        var first = CreateProvider("Microsoft.Data.Sqlite");
        var last = CreateProvider("Microsoft.Data.Sqlite");
        var selector = new DatabaseProviderSelector([first, last]);

        Assert.That(selector.Select("Microsoft.Data.Sqlite"), Is.SameAs(last));
    }
}
