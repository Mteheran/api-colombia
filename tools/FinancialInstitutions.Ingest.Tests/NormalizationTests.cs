using System.Text;
using System.Text.Json;
using FinancialInstitutions.Ingest.Models;
using FinancialInstitutions.Ingest.Normalization;
using FinancialInstitutions.Ingest.Parsing;
using FinancialInstitutions.Ingest.Snapshot;

namespace FinancialInstitutions.Ingest.Tests;

public class EntityNormalizerTests
{
    private static IReadOnlyList<FinancialInstitution> Baseline() =>
        EntityNormalizer.Normalize(CsvReader.Parse(Fixtures.Bytes("raw.csv")));

    private static FinancialInstitution Get(IEnumerable<FinancialInstitution> entities, int type, int code) =>
        entities.Single(e => e.EntityTypeCode == type && e.EntityCode == code);

    [Fact]
    public void Maps_every_source_column_to_its_english_property()
    {
        var bank = Get(Baseline(), 1, 1);

        Assert.Equal(1, bank.EntityTypeCode);
        Assert.Equal(1, bank.EntityCode);
        Assert.Equal("BANCO DE PRUEBA S.A.", bank.LegalName);
        Assert.Equal("Calle 10 No. 20 - 30", bank.Address);
        Assert.Equal("BOGOTÁ D.C.", bank.CityName);
        Assert.Equal("8600000011", bank.TaxId);
        Assert.Equal("Presidente", bank.LegalRepresentativeTitle);
        Assert.Equal("JOSÉ GÓMEZ", bank.LegalRepresentative);
        Assert.Equal("notificaciones@bancoprueba.example", bank.Email);
        Assert.Equal("www.bancoprueba.example", bank.Website);
    }

    [Fact]
    public void Trims_but_keeps_inner_text_and_accents()
    {
        var bank = Get(Baseline(), 1, 2);

        Assert.Equal("BANCO EJEMPLO S.A., que podrá usar la sigla \"EJEMPLO\"", bank.LegalName);
        Assert.Equal("MEDELLÍN", bank.CityName);
    }

    [Fact]
    public void Pendiente_placeholders_and_blanks_become_null()
    {
        var entities = Baseline();
        var placeholderBank = Get(entities, 1, 2);
        var newBank = Get(entities, 1, 9);

        Assert.Null(placeholderBank.LegalRepresentativeTitle); // "Pendiente"
        Assert.Null(placeholderBank.LegalRepresentative);      // "Pendiente Pendiente"
        Assert.Null(placeholderBank.Website);                  // "Pendiente"
        Assert.Null(newBank.CityName);                         // "Pendiente"
        Assert.Null(newBank.Website);                          // ""
    }

    [Theory]
    [InlineData("Pendiente", null)]
    [InlineData("  PENDIENTE  pendiente ", null)]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData("Pendiente de registro", "Pendiente de registro")]
    [InlineData(" Bogotá ", "Bogotá")]
    public void Clean_rules(string raw, string? expected)
    {
        Assert.Equal(expected, EntityNormalizer.Clean(raw));
    }

    [Fact]
    public void Keeps_line_breaks_inside_values()
    {
        Assert.Equal("Avenida 1\nTorre B", Get(Baseline(), 1, 7).Address);
    }

    [Fact]
    public void Tax_id_stays_text()
    {
        var table = new CsvTable(Header(), [Row("1", "1", "X", nit: "0012345678")]);

        Assert.Equal("0012345678", EntityNormalizer.Normalize(table).Single().TaxId);
    }

    [Fact]
    public void Sorts_by_entity_type_then_code_numerically()
    {
        var keys = Baseline().Select(e => e.Key).ToList();

        Assert.Equal(
            ["1:1", "1:2", "1:7", "1:9", "2:1", "4:3", "4:5", "4:8", "4:12", "5:4", "5:6", "128:1", "128:2", "128:3", "128:4"],
            keys);
    }

    [Fact]
    public void Output_does_not_depend_on_source_row_order()
    {
        var table = CsvReader.Parse(Fixtures.Bytes("raw.csv"));
        var reversed = new CsvTable(table.Header, table.Rows.Reverse().ToList());

        Assert.Equal(EntityNormalizer.Normalize(table), EntityNormalizer.Normalize(reversed));
    }

    [Fact]
    public void Duplicate_keys_are_rejected()
    {
        var table = new CsvTable(Header(), [Row("1", "1", "A"), Row("1", "1", "B")]);

        var ex = Assert.Throws<DataIntegrityException>(() => EntityNormalizer.Normalize(table));
        Assert.Contains("1:1", ex.Message);
    }

    [Fact]
    public void Missing_legal_name_is_rejected()
    {
        var table = new CsvTable(Header(), [Row("1", "1", "Pendiente")]);

        Assert.Throws<DataIntegrityException>(() => EntityNormalizer.Normalize(table));
    }

    [Fact]
    public void Non_integer_code_is_rejected()
    {
        var table = new CsvTable(Header(), [Row("1", "1.5", "A")]);

        Assert.Throws<DataIntegrityException>(() => EntityNormalizer.Normalize(table));
    }

    [Fact]
    public void Header_order_does_not_matter()
    {
        var header = Header().Reverse().ToList();
        var row = Row("4", "3", "CF").Reverse().ToList();

        var entity = EntityNormalizer.Normalize(new CsvTable(header, [row])).Single();

        Assert.Equal(4, entity.EntityTypeCode);
        Assert.Equal("CF", entity.LegalName);
    }

    [Fact]
    public void In_scope_keeps_only_banks_financing_companies_and_sedpes()
    {
        var inScope = EntityNormalizer.InScope(Baseline());

        Assert.Equal(12, inScope.Count);
        Assert.All(inScope, e => Assert.Contains(e.EntityTypeCode, new[] { 1, 4, 128 }));
    }

    private static IReadOnlyList<string> Header() => ColumnMap.Columns.Select(c => c.SourceField).ToList();

    private static IReadOnlyList<string> Row(string type, string code, string name, string nit = "123") =>
        [type, code, name, "dir", "city", nit, "title", "rep", "e@x", "w"];
}

public class SnapshotSerializerTests
{
    private static IReadOnlyList<FinancialInstitution> Baseline() =>
        EntityNormalizer.Normalize(CsvReader.Parse(Fixtures.Bytes("raw.csv")));

    [Fact]
    public void Entities_use_camel_case_english_property_names_only()
    {
        using var doc = JsonDocument.Parse(SnapshotSerializer.SerializeEntities(Baseline()));
        var names = doc.RootElement[0].EnumerateObject().Select(p => p.Name).ToList();

        Assert.Equal(ColumnMap.Columns.Select(c => c.Property), names);
        Assert.DoesNotContain(names, n => n.Contains('_'));
    }

    [Fact]
    public void Serialization_is_deterministic_and_order_independent()
    {
        var entities = Baseline();
        var shuffled = entities.OrderBy(e => e.LegalName, StringComparer.Ordinal).ToList();

        Assert.Equal(SnapshotSerializer.SerializeEntities(entities), SnapshotSerializer.SerializeEntities(shuffled));
        Assert.Equal(SnapshotSerializer.SerializeScope(entities), SnapshotSerializer.SerializeScope(shuffled));
    }

    [Fact]
    public void Output_is_lf_utf8_without_bom_with_literal_accents_and_trailing_newline()
    {
        var bytes = SnapshotSerializer.SerializeEntities(Baseline());
        var text = Encoding.UTF8.GetString(bytes);

        Assert.NotEqual(0xEF, bytes[0]);
        Assert.DoesNotContain("\r", text);
        Assert.EndsWith("]\n", text);
        Assert.Contains("BOGOTÁ D.C.", text);
        Assert.DoesNotContain("\\u00", text);
        Assert.Contains("\"website\": null", text);
    }

    [Fact]
    public void Entities_round_trip()
    {
        var entities = Baseline();

        Assert.Equal(entities, SnapshotSerializer.DeserializeEntities(SnapshotSerializer.SerializeEntities(entities)));
    }

    [Fact]
    public void Scope_lists_type_labels_counts_and_only_in_scope_entities()
    {
        using var doc = JsonDocument.Parse(SnapshotSerializer.SerializeScope(Baseline()));
        var types = doc.RootElement.GetProperty("entityTypes").EnumerateArray().ToList();
        var entities = doc.RootElement.GetProperty("entities").EnumerateArray().ToList();

        Assert.Equal([1, 4, 128], types.Select(t => t.GetProperty("code").GetInt32()));
        Assert.Equal([4, 4, 4], types.Select(t => t.GetProperty("count").GetInt32()));
        Assert.Equal("Bank", types[0].GetProperty("nameEn").GetString());
        Assert.Equal("Establecimiento bancario", types[0].GetProperty("nameEs").GetString());
        Assert.Equal(12, entities.Count);
    }

    [Fact]
    public void Metadata_round_trips_with_utc_timestamps_and_numeric_count_keys()
    {
        var metadata = IngestRunner.BuildMetadata(
            Source.DatasetMetadata.Parse(Fixtures.Text("metadata.json")),
            "abc",
            Baseline(),
            new DateTimeOffset(2026, 11, 29, 16, 40, 5, TimeSpan.FromHours(-5)));

        var bytes = SnapshotSerializer.SerializeMetadata(metadata);
        var text = Encoding.UTF8.GetString(bytes);
        var back = SnapshotSerializer.DeserializeMetadata(bytes);

        Assert.Contains("\"retrievedAt\": \"2026-11-29T21:40:05Z\"", text);
        Assert.Contains("\"sourceRowsUpdatedAt\": \"2026-11-27T13:00:04Z\"", text);
        Assert.Equal(metadata.RetrievedAt, back.RetrievedAt);
        Assert.Equal(15, back.RowCounts.Total);
        Assert.Equal(12, back.RowCounts.InScope);
        Assert.Equal([1, 2, 4, 5, 128], back.RowCounts.ByEntityType.Keys);
        Assert.Equal(ColumnMap.Columns, back.Columns);
    }

    [Fact]
    public void Row_counts_include_in_scope_types_with_zero_rows()
    {
        var counts = SnapshotRowCounts.From([]);

        Assert.Equal(0, counts.Total);
        Assert.Equal([1, 4, 128], counts.InScopeByEntityType.Keys);
        Assert.All(counts.InScopeByEntityType.Values, v => Assert.Equal(0, v));
    }
}
