using EfSchemaDiff.Core.Models;
using EfSchemaDiff.Infrastructure.Providers.SqlServer;
using Microsoft.Data.SqlClient;
using Testcontainers.MsSql;

namespace EfSchemaDiff.IntegrationTests;

/// <summary>
/// Spins up a throw-away SQL Server instance via Testcontainers, creates a dedicated
/// database, and applies a known DDL schema. Shared across all tests in a class so the
/// (relatively slow) container start-up happens once.
/// </summary>
public sealed class SqlServerFixture : IAsyncLifetime
{
    private const string DatabaseName = "DriftTests";

    private readonly MsSqlContainer _container = new MsSqlBuilder().Build();

    /// <summary>Connection string pointing at the seeded <c>DriftTests</c> database.</summary>
    public string ConnectionString { get; private set; } = string.Empty;

    /// <summary>The database schema as read by <see cref="SqlServerSchemaReader"/> (read once).</summary>
    public DatabaseSchema Schema { get; private set; } = new();

    public async Task InitializeAsync()
    {
        await _container.StartAsync();

        // The container's default connection string targets 'master'.
        var masterConnectionString = _container.GetConnectionString();

        await using (var master = new SqlConnection(masterConnectionString))
        {
            await master.OpenAsync();
            await ExecuteAsync(master, $"CREATE DATABASE [{DatabaseName}];");
        }

        ConnectionString = new SqlConnectionStringBuilder(masterConnectionString)
        {
            InitialCatalog = DatabaseName,
        }.ConnectionString;

        await using (var connection = new SqlConnection(ConnectionString))
        {
            await connection.OpenAsync();

            foreach (var statement in DdlStatements)
                await ExecuteAsync(connection, statement);
        }

        Schema = await new SqlServerSchemaReader().ReadAsync(ConnectionString);
    }

    public async Task DisposeAsync() => await _container.DisposeAsync();

    private static async Task ExecuteAsync(SqlConnection connection, string sql)
    {
        await using var command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    // Ordered so that referenced tables are created before their dependents.
    private static readonly string[] DdlStatements =
    [
        """
        CREATE TABLE dbo.Customers (
            Id    INT            NOT NULL IDENTITY(1,1),
            Name  NVARCHAR(200)  NOT NULL,
            Email NVARCHAR(256)  NULL,
            CONSTRAINT PK_Customers      PRIMARY KEY (Id),
            CONSTRAINT UQ_Customers_Email UNIQUE (Email)
        );
        """,

        """
        CREATE TABLE dbo.Orders (
            Id         INT            NOT NULL IDENTITY(1,1),
            CustomerId INT            NOT NULL,
            Total      DECIMAL(18,2)  NOT NULL,
            Quantity   INT            NOT NULL,
            LineTotal  AS (Total * Quantity),
            Notes      NVARCHAR(MAX)  NULL,
            Status     INT            NOT NULL CONSTRAINT DF_Orders_Status DEFAULT (0),
            CONSTRAINT PK_Orders           PRIMARY KEY (Id),
            CONSTRAINT FK_Orders_Customers FOREIGN KEY (CustomerId) REFERENCES dbo.Customers (Id)
        );
        """,

        "CREATE INDEX IX_Orders_CustomerId ON dbo.Orders (CustomerId);",
    ];
}
