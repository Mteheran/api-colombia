using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using FinancialInstitutions.Ingest.Models;

namespace FinancialInstitutions.Ingest.Snapshot;

/// <summary>
/// Serializes snapshot files deterministically: camelCase English property names (the same casing
/// the API serves), two-space indentation, LF line endings, accents written as-is rather than as
/// <c>á</c> escapes, explicit <c>null</c>s, and a trailing newline. The same input always
/// produces the same bytes, so a git diff shows only real data changes.
/// </summary>
public static class SnapshotSerializer
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DictionaryKeyPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        IndentSize = 2,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        Converters = { new UtcDateTimeOffsetConverter() },
    };

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    public static byte[] SerializeEntities(IReadOnlyList<FinancialInstitution> entities) =>
        ToBytes(Sorted(entities).Select(ToDocument).ToList());

    public static byte[] SerializeScope(IReadOnlyList<FinancialInstitution> entities)
    {
        var sorted = Sorted(entities);
        var types = Scope.EntityTypes
            .Select(t => new ScopeEntityType(t.Code, t.NameEs, t.NameEn, sorted.Count(e => e.EntityTypeCode == t.Code)))
            .ToList();
        var inScope = sorted.Where(e => Scope.Contains(e.EntityTypeCode)).Select(ToDocument).ToList();
        return ToBytes(new { entityTypes = types, entities = inScope });
    }

    public static byte[] SerializeMetadata(SnapshotMetadata metadata) => ToBytes(metadata);

    public static IReadOnlyList<FinancialInstitution> DeserializeEntities(byte[] json) =>
        JsonSerializer.Deserialize<List<EntityDocument>>(json, Options)!.Select(FromDocument).ToList();

    public static SnapshotMetadata DeserializeMetadata(byte[] json) =>
        JsonSerializer.Deserialize<SnapshotMetadata>(json, Options)!;

    private static byte[] ToBytes<T>(T value) => Utf8NoBom.GetBytes(JsonSerializer.Serialize(value, Options) + "\n");

    private static List<FinancialInstitution> Sorted(IEnumerable<FinancialInstitution> entities) =>
        Normalization.EntityNormalizer.Sort(entities).ToList();

    // A plain document type keeps the computed Key property out of the JSON and fixes property order.
    private sealed record EntityDocument(
        int EntityTypeCode,
        int EntityCode,
        string LegalName,
        string? Address,
        string? CityName,
        string? TaxId,
        string? LegalRepresentativeTitle,
        string? LegalRepresentative,
        string? Email,
        string? Website);

    private static EntityDocument ToDocument(FinancialInstitution e) => new(
        e.EntityTypeCode, e.EntityCode, e.LegalName, e.Address, e.CityName, e.TaxId,
        e.LegalRepresentativeTitle, e.LegalRepresentative, e.Email, e.Website);

    private static FinancialInstitution FromDocument(EntityDocument d) => new()
    {
        EntityTypeCode = d.EntityTypeCode,
        EntityCode = d.EntityCode,
        LegalName = d.LegalName,
        Address = d.Address,
        CityName = d.CityName,
        TaxId = d.TaxId,
        LegalRepresentativeTitle = d.LegalRepresentativeTitle,
        LegalRepresentative = d.LegalRepresentative,
        Email = d.Email,
        Website = d.Website,
    };

    /// <summary>Writes timestamps as UTC ISO 8601 to the second, e.g. <c>2026-11-27T13:00:04Z</c>.</summary>
    private sealed class UtcDateTimeOffsetConverter : JsonConverter<DateTimeOffset>
    {
        public override DateTimeOffset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            DateTimeOffset.Parse(reader.GetString()!, System.Globalization.CultureInfo.InvariantCulture);

        public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options) =>
            writer.WriteStringValue(Format(value));
    }

    public static string Format(DateTimeOffset value) =>
        value.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture);
}
