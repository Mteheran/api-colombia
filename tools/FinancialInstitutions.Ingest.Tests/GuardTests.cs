using System.Text;
using FinancialInstitutions.Ingest.Guards;
using FinancialInstitutions.Ingest.Models;
using FinancialInstitutions.Ingest.Normalization;
using FinancialInstitutions.Ingest.Parsing;
using FinancialInstitutions.Ingest.Source;

namespace FinancialInstitutions.Ingest.Tests;

public class SchemaGuardTests
{
    private static CsvTable Csv(string name = "raw.csv") => CsvReader.Parse(Fixtures.Bytes(name));

    private static IReadOnlyList<SourceColumn> Columns(string metadata) => DatasetMetadata.Parse(Fixtures.Text(metadata)).Columns;

    [Fact]
    public void Expected_schema_passes()
    {
        Assert.Empty(SchemaGuard.Check(ColumnMap.ExpectedSchema, Columns("metadata.json"), Csv()));
    }

    [Fact]
    public void Renamed_column_reports_removed_and_added()
    {
        var problems = SchemaGuard.Check(ColumnMap.ExpectedSchema, Columns("metadata-renamed-column.json"), Csv());

        Assert.Contains(problems, p => p.Contains("removed or renamed") && p.Contains("`ciudad`"));
        Assert.Contains(problems, p => p.Contains("Column added") && p.Contains("`municipio`"));
    }

    [Fact]
    public void Declared_type_change_is_reported()
    {
        var problems = SchemaGuard.Check(ColumnMap.ExpectedSchema, Columns("metadata-type-changed.json"), Csv());

        Assert.Contains(problems, p => p.Contains("type changed") && p.Contains("`cod_entidad`"));
    }

    [Fact]
    public void Added_column_is_reported()
    {
        var columns = Columns("metadata.json").Append(new SourceColumn("telefono", "text")).ToList();

        var problems = SchemaGuard.Check(ColumnMap.ExpectedSchema, columns, Csv());

        Assert.Contains(problems, p => p.Contains("Column added") && p.Contains("`telefono`"));
    }

    [Fact]
    public void Csv_header_disagreeing_with_metadata_is_reported()
    {
        var csv = Fixtures.Text("raw.csv").Replace("\"ciudad\"", "\"municipio\"");

        var problems = SchemaGuard.Check(ColumnMap.ExpectedSchema, Columns("metadata.json"), CsvReader.Parse(Encoding.UTF8.GetBytes(csv)));

        Assert.Contains(problems, p => p.Contains("CSV header"));
    }

    [Fact]
    public void Non_numeric_value_in_a_number_column_is_a_type_change()
    {
        var csv = Fixtures.Text("raw.csv").Replace("\"8600000011\"", "\"860.000.001-1\"");

        var problems = SchemaGuard.Check(ColumnMap.ExpectedSchema, Columns("metadata.json"), CsvReader.Parse(Encoding.UTF8.GetBytes(csv)));

        var problem = Assert.Single(problems);
        Assert.Contains("`numeroidentificacion`", problem);
        Assert.Contains("860.000.001-1", problem);
    }

    [Fact]
    public void Duplicate_metadata_column_is_reported()
    {
        var columns = Columns("metadata.json").Append(new SourceColumn("ciudad", "text")).ToList();

        Assert.Contains(SchemaGuard.Check(ColumnMap.ExpectedSchema, columns, Csv()), p => p.Contains("more than once"));
    }
}

public class AvailabilityGuardTests
{
    private static IReadOnlyList<FinancialInstitution> Baseline() =>
        EntityNormalizer.Normalize(CsvReader.Parse(Fixtures.Bytes("raw.csv")));

    [Fact]
    public void Good_payload_passes()
    {
        Assert.Empty(AvailabilityGuard.CheckPayload(Fixtures.Bytes("raw.csv"), "text/csv"));
        Assert.Empty(AvailabilityGuard.CheckPayload(Fixtures.Bytes("raw.csv"), null));
    }

    [Fact]
    public void Empty_payload_fails()
    {
        Assert.Contains("empty", Assert.Single(AvailabilityGuard.CheckPayload([], "text/csv")));
    }

    [Fact]
    public void Html_error_page_fails()
    {
        var problems = AvailabilityGuard.CheckPayload(Fixtures.Bytes("error-page.html"), "text/html");

        Assert.Contains(problems, p => p.Contains("HTML"));
        Assert.Contains(problems, p => p.Contains("text/html"));
    }

    [Fact]
    public void Same_count_as_source_and_previous_passes()
    {
        var entities = Baseline();

        Assert.Empty(AvailabilityGuard.CheckCounts(entities, 15, entities));
    }

    [Fact]
    public void First_run_without_previous_snapshot_checks_only_the_source_count()
    {
        Assert.Empty(AvailabilityGuard.CheckCounts(Baseline(), 15, null));
    }

    [Fact]
    public void Row_count_disagreeing_with_source_count_fails()
    {
        Assert.Contains("source reports 456", Assert.Single(AvailabilityGuard.CheckCounts(Baseline(), 456, null)));
    }

    [Fact]
    public void Header_only_csv_fails()
    {
        Assert.Contains("no rows", Assert.Single(AvailabilityGuard.CheckCounts([], 0, Baseline())));
    }

    [Fact]
    public void Large_total_drop_fails()
    {
        var previous = Baseline();
        var current = previous.Where(e => !Scope.Contains(e.EntityTypeCode) || e.EntityCode != 1).Take(12).ToList();

        var problems = AvailabilityGuard.CheckCounts(current, current.Count, previous);

        Assert.Contains(problems, p => p.Contains("Row count fell from 15"));
    }

    [Fact]
    public void In_scope_type_disappearing_fails_even_when_total_drop_is_small()
    {
        var previous = Baseline().Concat(Enumerable.Range(100, 40).Select(i => Entity(5, i))).ToList();
        var current = previous.Where(e => e.EntityTypeCode != 128).ToList(); // 4 of 55 rows (7%)

        var problems = AvailabilityGuard.CheckCounts(current, current.Count, previous);

        var problem = Assert.Single(problems);
        Assert.Contains("type 128", problem);
        Assert.Contains("from 4 to 0", problem);
    }

    [Fact]
    public void In_scope_drop_at_the_threshold_passes_and_above_it_fails()
    {
        var previous = Baseline().Concat(Enumerable.Range(100, 40).Select(i => Entity(5, i))).ToList();
        var oneBankLess = previous.Where(e => e.Key != "1:9").ToList();         // 4 → 3 banks: 25%
        var twoBanksLess = previous.Where(e => e.Key is not ("1:9" or "1:7")).ToList(); // 4 → 2: 50%

        Assert.Empty(AvailabilityGuard.CheckCounts(oneBankLess, oneBankLess.Count, previous));
        Assert.Contains(AvailabilityGuard.CheckCounts(twoBanksLess, twoBanksLess.Count, previous), p => p.Contains("Bank (type 1)"));
    }

    [Fact]
    public void Growth_is_never_a_failure()
    {
        var previous = Baseline();
        var current = previous.Concat(Enumerable.Range(100, 30).Select(i => Entity(1, i))).ToList();

        Assert.Empty(AvailabilityGuard.CheckCounts(current, current.Count, previous));
    }

    private static FinancialInstitution Entity(int type, int code) =>
        new() { EntityTypeCode = type, EntityCode = code, LegalName = $"ENTITY {type}:{code}" };
}
