// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.EntityFrameworkCore;
using Umbraco.Community.PagespeedOptimizer.Core.Models;
using Umbraco.Community.PagespeedOptimizer.Infrastructure.Persistence;

namespace Umbraco.Community.PagespeedOptimizer.Integration.Tests.Persistence;

/// <summary>
/// Tests the media exception migrations on SQLite and SQL Server: a fresh install, the column types, and an upgrade
/// from the schema the shipped package (17.2.x) left behind.
/// </summary>
internal sealed class MigrationTests : MediaExceptionDatabaseFixture
{
    private const string InitialCreate = "20260630132738_InitialCreate";

    private const string TableName = "PageSpeedOptimizer_MediaExceptions";

    // Upper case, as EF Core's SQLite provider writes a Guid; SQL Server accepts it as a uniqueidentifier literal.
    private const string ShippedId = "6F1B0E5A-4C2D-4E8B-9A7F-1D2C3B4A5E60";

    private const string ShippedMediaKey = "0A9B8C7D-6E5F-4A3B-8C2D-1E0F9A8B7C6D";

    /// <summary>
    /// The history table and media exception table exactly as the shipped SQL Server migration created them.
    /// </summary>
    private const string ShippedSqlServerSchema =
        """
        CREATE TABLE [__EFMigrationsHistory] (
            [MigrationId] nvarchar(150) NOT NULL,
            [ProductVersion] nvarchar(32) NOT NULL,
            CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
        );
        CREATE TABLE [PageSpeedOptimizer_MediaExceptions] (
            [Id] uniqueidentifier NOT NULL,
            [MediaKey] uniqueidentifier NOT NULL,
            [Quality] int NOT NULL,
            [ForceWebp] bit NOT NULL,
            CONSTRAINT [PK_PageSpeedOptimizer_MediaExceptions] PRIMARY KEY ([Id])
        );
        """;

    /// <summary>
    /// The history table and media exception table exactly as the shipped SQLite migration created them.
    /// </summary>
    private const string ShippedSqliteSchema =
        """
        CREATE TABLE "__EFMigrationsHistory" (
            "MigrationId" TEXT NOT NULL CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY,
            "ProductVersion" TEXT NOT NULL
        );
        CREATE TABLE "PageSpeedOptimizer_MediaExceptions" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_PageSpeedOptimizer_MediaExceptions" PRIMARY KEY,
            "MediaKey" TEXT NOT NULL,
            "Quality" INTEGER NOT NULL,
            "ForceWebp" INTEGER NOT NULL
        );
        """;

    /// <summary>
    /// The rows the shipped package left: its history row and one media exception (quality 42, WebP forced).
    /// </summary>
    private const string ShippedRows =
        "INSERT INTO __EFMigrationsHistory (MigrationId, ProductVersion) VALUES ('" + InitialCreate + "', '10.0.6'); " +
        "INSERT INTO PageSpeedOptimizer_MediaExceptions (Id, MediaKey, Quality, ForceWebp) " +
        "VALUES ('" + ShippedId + "', '" + ShippedMediaKey + "', 42, 1);";

    /// <summary>
    /// Initializes a new instance of the <see cref="MigrationTests"/> class.
    /// </summary>
    /// <param name="database">The database to run on.</param>
    public MigrationTests(MediaExceptionDatabase database)
        : base(database)
    {
    }

    /// <summary>
    /// Tests that migrating a fresh database records only the initial migration and creates a usable table.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Fresh_Database_Creates_Table_And_Records_InitialCreate()
    {
        string connectionString = await this.CreateEmptyDatabaseAsync();
        var entity = new MediaException { Id = Guid.NewGuid(), MediaKey = Guid.NewGuid(), Quality = 65, ForceWebp = true };

        await using (PageSpeedOptimizerDbContext dbContext = this.CreateContext(connectionString))
        {
            await dbContext.Database.MigrateAsync();

            IEnumerable<string> applied = await dbContext.Database.GetAppliedMigrationsAsync();
            Assert.That(applied, Is.EqualTo(new[] { InitialCreate }));

            dbContext.MediaExceptions.Add(entity);
            await dbContext.SaveChangesAsync();
        }

        await using (PageSpeedOptimizerDbContext dbContext = this.CreateContext(connectionString))
        {
            MediaException? stored = await dbContext.MediaExceptions.SingleOrDefaultAsync(x => x.Id == entity.Id);

            Assert.That(stored, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(stored!.MediaKey, Is.EqualTo(entity.MediaKey));
                Assert.That(stored.Quality, Is.EqualTo(65));
                Assert.That(stored.ForceWebp, Is.True);
            });
        }
    }

    /// <summary>
    /// Tests that the migrated table has the provider's column types and that every column is non-null.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Fresh_Database_Has_Expected_Column_Types()
    {
        string connectionString = await this.CreateEmptyDatabaseAsync();
        await using PageSpeedOptimizerDbContext dbContext = this.CreateContext(connectionString);
        await dbContext.Database.MigrateAsync();

        string sql = this.Database == MediaExceptionDatabase.Sqlite
            ? "SELECT name AS Name, type AS Type, CASE \"notnull\" WHEN 1 THEN 'NO' ELSE 'YES' END AS IsNullable " +
              "FROM pragma_table_info('" + TableName + "')"
            : "SELECT COLUMN_NAME AS Name, DATA_TYPE AS Type, IS_NULLABLE AS IsNullable FROM INFORMATION_SCHEMA.COLUMNS " +
              "WHERE TABLE_SCHEMA = 'dbo' AND TABLE_NAME = '" + TableName + "'";
        List<ColumnInfo> columns = await dbContext.Database.SqlQueryRaw<ColumnInfo>(sql).ToListAsync();

        (string Guid, string Int, string Bool) types = this.Database == MediaExceptionDatabase.Sqlite
            ? ("TEXT", "INTEGER", "INTEGER")
            : ("uniqueidentifier", "int", "bit");
        var expected = new Dictionary<string, string>
        {
            ["Id"] = types.Guid,
            ["MediaKey"] = types.Guid,
            ["Quality"] = types.Int,
            ["ForceWebp"] = types.Bool,
        };

        Assert.Multiple(() =>
        {
            Assert.That(columns.Select(c => c.Name), Is.EquivalentTo(expected.Keys));
            foreach (ColumnInfo column in columns)
            {
                Assert.That(column.Type, Is.EqualTo(expected[column.Name]).IgnoreCase, $"Type of {column.Name}");
                Assert.That(column.IsNullable, Is.EqualTo("NO"), $"Nullability of {column.Name}");
            }
        });
    }

    /// <summary>
    /// Tests that a database the shipped package migrated needs no migration and keeps its rows (review focus 4).
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Upgrade_From_Shipped_Schema_Applies_Nothing_And_Keeps_Rows()
    {
        string connectionString = await this.CreateEmptyDatabaseAsync();
        await using (PageSpeedOptimizerDbContext dbContext = this.CreateContext(connectionString))
        {
            await dbContext.Database.ExecuteSqlRawAsync(
                this.Database == MediaExceptionDatabase.Sqlite ? ShippedSqliteSchema : ShippedSqlServerSchema);
            await dbContext.Database.ExecuteSqlRawAsync(ShippedRows);
        }

        await using (PageSpeedOptimizerDbContext dbContext = this.CreateContext(connectionString))
        {
            Assert.That(await dbContext.Database.GetPendingMigrationsAsync(), Is.Empty, "Pending before migrating");

            await dbContext.Database.MigrateAsync();

            Assert.That(await dbContext.Database.GetPendingMigrationsAsync(), Is.Empty, "Pending after migrating");
            Assert.That(await dbContext.Database.GetAppliedMigrationsAsync(), Is.EqualTo(new[] { InitialCreate }));
        }

        await using (PageSpeedOptimizerDbContext dbContext = this.CreateContext(connectionString))
        {
            List<MediaException> rows = await dbContext.MediaExceptions.ToListAsync();

            Assert.That(rows, Has.Count.EqualTo(1));
            Assert.Multiple(() =>
            {
                Assert.That(rows[0].Id, Is.EqualTo(Guid.Parse(ShippedId)));
                Assert.That(rows[0].MediaKey, Is.EqualTo(Guid.Parse(ShippedMediaKey)));
                Assert.That(rows[0].Quality, Is.EqualTo(42));
                Assert.That(rows[0].ForceWebp, Is.True);
            });
        }
    }

    /// <summary>
    /// Tests that migrating an already migrated database changes nothing and keeps its rows.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Migrating_Twice_Is_Harmless()
    {
        string connectionString = await this.CreateEmptyDatabaseAsync();
        var entity = new MediaException { Id = Guid.NewGuid(), MediaKey = Guid.NewGuid(), Quality = 80, ForceWebp = false };

        await using (PageSpeedOptimizerDbContext dbContext = this.CreateContext(connectionString))
        {
            await dbContext.Database.MigrateAsync();
            dbContext.MediaExceptions.Add(entity);
            await dbContext.SaveChangesAsync();
        }

        await using (PageSpeedOptimizerDbContext dbContext = this.CreateContext(connectionString))
        {
            await dbContext.Database.MigrateAsync();

            IEnumerable<string> applied = await dbContext.Database.GetAppliedMigrationsAsync();
            IEnumerable<string> pending = await dbContext.Database.GetPendingMigrationsAsync();
            int count = await dbContext.MediaExceptions.CountAsync();

            Assert.Multiple(() =>
            {
                Assert.That(applied, Is.EqualTo(new[] { InitialCreate }));
                Assert.That(pending, Is.Empty);
                Assert.That(count, Is.EqualTo(1));
            });
        }
    }

    /// <summary>
    /// A column of the media exception table, as the provider's catalog describes it.
    /// </summary>
    private sealed class ColumnInfo
    {
        /// <summary>
        /// Gets or sets the column name.
        /// </summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the column's store type.
        /// </summary>
        public string Type { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets <c>YES</c> when the column allows null, otherwise <c>NO</c>.
        /// </summary>
        public string IsNullable { get; set; } = string.Empty;
    }
}
