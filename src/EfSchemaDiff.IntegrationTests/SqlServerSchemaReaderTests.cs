using EfSchemaDiff.Core.Models;

namespace EfSchemaDiff.IntegrationTests;

/// <summary>
/// End-to-end tests for <see cref="EfSchemaDiff.Infrastructure.Providers.SqlServer.SqlServerSchemaReader"/>
/// against a real SQL Server instance. This covers the component with the most raw SQL and the
/// highest risk of provider-specific mistakes, which unit tests cannot exercise.
/// </summary>
[Trait("Category", "Integration")]
public sealed class SqlServerSchemaReaderTests : IClassFixture<SqlServerFixture>
{
    private readonly SqlServerFixture _fixture;

    public SqlServerSchemaReaderTests(SqlServerFixture fixture) => _fixture = fixture;

    private TableDefinition Table(string name) =>
        _fixture.Schema.Tables.Single(t =>
            string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));

    private ColumnDefinition Column(string table, string column) =>
        Table(table).Columns.Single(c =>
            string.Equals(c.Name, column, StringComparison.OrdinalIgnoreCase));

    [Fact]
    public void Reads_only_the_seeded_user_tables()
    {
        _fixture.Schema.Tables.Select(t => t.Name)
            .Should().BeEquivalentTo(new[] { "Customers", "Orders" });
    }

    [Fact]
    public void Reads_primary_key_columns()
    {
        Table("Orders").PrimaryKeyColumns.Should().ContainSingle().Which.Should().Be("Id");
        Table("Customers").PrimaryKeyColumns.Should().ContainSingle().Which.Should().Be("Id");
    }

    [Fact]
    public void Reads_nullability()
    {
        Column("Customers", "Name").IsNullable.Should().BeFalse();
        Column("Customers", "Email").IsNullable.Should().BeTrue();
    }

    [Fact]
    public void Reads_decimal_precision_and_scale()
    {
        var total = Column("Orders", "Total");

        total.Precision.Should().Be(18);
        total.Scale.Should().Be(2);
        total.StoreType.Should().Be("decimal(18,2)");
    }

    [Fact]
    public void Reads_bounded_nvarchar_max_length()
    {
        var name = Column("Customers", "Name");

        name.MaxLength.Should().Be(200);
        name.StoreType.Should().Be("nvarchar(200)");
    }

    [Fact]
    public void Reads_nvarchar_max_as_unbounded()
    {
        var notes = Column("Orders", "Notes");

        notes.MaxLength.Should().BeNull();
        notes.StoreType.Should().Be("nvarchar(max)");
    }

    [Fact]
    public void Detects_computed_columns()
    {
        var lineTotal = Column("Orders", "LineTotal");

        lineTotal.IsComputed.Should().BeTrue();
        lineTotal.ComputedColumnSql.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public void Reads_column_default_values()
    {
        var status = Column("Orders", "Status");

        status.DefaultValueSql.Should().NotBeNullOrWhiteSpace();
        status.DefaultValueSql.Should().Contain("0");
    }

    [Fact]
    public void Reads_foreign_keys_with_columns_and_principal()
    {
        var fk = Table("Orders").ForeignKeys.Should().ContainSingle().Subject;

        fk.Name.Should().Be("FK_Orders_Customers");
        fk.Columns.Should().BeEquivalentTo(new[] { "CustomerId" });
        fk.PrincipalTable.Should().Be("Customers");
        fk.PrincipalColumns.Should().BeEquivalentTo(new[] { "Id" });
    }

    [Fact]
    public void Reads_unique_constraints()
    {
        var uc = Table("Customers").UniqueConstraints.Should().ContainSingle().Subject;

        uc.Name.Should().Be("UQ_Customers_Email");
        uc.Columns.Should().BeEquivalentTo(new[] { "Email" });
    }

    [Fact]
    public void Reads_nonclustered_indexes_but_not_constraint_backing_indexes()
    {
        var indexes = Table("Orders").Indexes;

        indexes.Should().ContainSingle(i => i.Name == "IX_Orders_CustomerId");
        indexes.Single(i => i.Name == "IX_Orders_CustomerId")
            .Columns.Should().BeEquivalentTo(new[] { "CustomerId" });
    }
}
