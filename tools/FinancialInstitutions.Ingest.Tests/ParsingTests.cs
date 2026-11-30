using System.Text;
using FinancialInstitutions.Ingest.Models;
using FinancialInstitutions.Ingest.Parsing;
using FinancialInstitutions.Ingest.Source;

namespace FinancialInstitutions.Ingest.Tests;

public class CsvReaderTests
{
    private static CsvTable Parse(string text) => CsvReader.Parse(Encoding.UTF8.GetBytes(text));

    [Fact]
    public void Reads_header_and_rows()
    {
        var table = Parse("a,b\n1,2\n3,4\n");

        Assert.Equal(["a", "b"], table.Header);
        Assert.Equal(2, table.Rows.Count);
        Assert.Equal(["3", "4"], table.Rows[1]);
    }

    [Fact]
    public void Handles_quoted_commas_escaped_quotes_and_embedded_newlines()
    {
        var table = Parse("\"a\",\"b\"\n\"x, y\",\"say \"\"hi\"\"\"\n\"line1\nline2\",\"z\"\n");

        Assert.Equal("x, y", table.Rows[0][0]);
        Assert.Equal("say \"hi\"", table.Rows[0][1]);
        Assert.Equal("line1\nline2", table.Rows[1][0]);
    }

    [Fact]
    public void Accepts_crlf_bom_and_missing_trailing_newline()
    {
        var bytes = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes("a,b\r\n1,\r\n2,3")).ToArray();

        var table = CsvReader.Parse(bytes);

        Assert.Equal(["a", "b"], table.Header);
        Assert.Equal(["1", ""], table.Rows[0]);
        Assert.Equal(["2", "3"], table.Rows[1]);
    }

    [Fact]
    public void Keeps_accents()
    {
        var table = Parse("ciudad\n\"BOGOTÁ D.C.\"\n\"MEDELLÍN\"\n");

        Assert.Equal("BOGOTÁ D.C.", table.Rows[0][0]);
        Assert.Equal("MEDELLÍN", table.Rows[1][0]);
    }

    [Fact]
    public void Unterminated_quote_is_a_format_error()
    {
        var ex = Assert.Throws<CsvFormatException>(() => Parse("a,b\n\"1,2\n"));
        Assert.Contains("truncated", ex.Message);
    }

    [Fact]
    public void Ragged_row_is_a_format_error()
    {
        Assert.Throws<CsvFormatException>(() => Parse("a,b\n1,2,3\n"));
    }

    [Fact]
    public void Stray_quote_in_unquoted_field_is_a_format_error()
    {
        Assert.Throws<CsvFormatException>(() => Parse("a\nab\"c\n"));
    }

    [Fact]
    public void Empty_input_has_no_header()
    {
        Assert.Throws<CsvFormatException>(() => CsvReader.Parse([]));
    }

    [Fact]
    public void Invalid_utf8_is_rejected()
    {
        Assert.Throws<DecoderFallbackException>(() => CsvReader.Parse([0x61, 0x0A, 0xFF, 0xFE, 0x0A]));
    }

    [Fact]
    public void Parses_the_fixture()
    {
        var table = CsvReader.Parse(Fixtures.Bytes("raw.csv"));

        Assert.Equal(ColumnMap.Columns.Select(c => c.SourceField), table.Header);
        Assert.Equal(15, table.Rows.Count);
    }
}

public class DatasetMetadataTests
{
    [Fact]
    public void Parses_identity_license_update_time_and_columns()
    {
        var metadata = DatasetMetadata.Parse(Fixtures.Text("metadata.json"));

        Assert.Equal("sr9n-792w", metadata.Id);
        Assert.Equal("Entidades vigiladas por la Superfinanciera", metadata.Name); // double space collapsed
        Assert.StartsWith("Superintendencia Financiera de Colombia", metadata.Publisher);
        Assert.Equal("CC_40_BY_SA", metadata.LicenseId);
        Assert.Contains("Share Alike 4.0", metadata.LicenseName);
        Assert.Equal("http://creativecommons.org/licenses/by-sa/4.0/legalcode", metadata.LicenseUrl);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1795784404), metadata.RowsUpdatedAt);
    }

    [Fact]
    public void Ignores_system_columns()
    {
        var metadata = DatasetMetadata.Parse(Fixtures.Text("metadata.json"));

        Assert.DoesNotContain(metadata.Columns, c => c.FieldName.StartsWith(':'));
        Assert.Equal(ColumnMap.ExpectedSchema, metadata.Columns);
    }

    [Fact]
    public void Missing_optional_fields_fall_back()
    {
        var metadata = DatasetMetadata.Parse("""{"id":"x","name":"n","columns":[]}""");

        Assert.Equal("unknown", metadata.LicenseId);
        Assert.Equal("unknown", metadata.LicenseName);
        Assert.Null(metadata.RowsUpdatedAt);
        Assert.Empty(metadata.Columns);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"id":"x"}""")]
    [InlineData("[]")]
    public void Unexpected_documents_are_source_failures(string json)
    {
        Assert.Throws<SourceUnavailableException>(() => DatasetMetadata.Parse(json));
    }
}
