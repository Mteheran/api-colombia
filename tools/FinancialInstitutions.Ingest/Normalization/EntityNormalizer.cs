using System.Globalization;
using System.Text.RegularExpressions;
using FinancialInstitutions.Ingest.Models;
using FinancialInstitutions.Ingest.Parsing;

namespace FinancialInstitutions.Ingest.Normalization;

public sealed class DataIntegrityException(string message) : Exception(message);

/// <summary>
/// Turns parsed CSV rows into <see cref="FinancialInstitution"/> records:
/// values are trimmed (accents and inner spacing kept as published), the SFC's "Pendiente"
/// placeholders and empty strings become <c>null</c>, codes become integers, and the result is
/// sorted by entity type and code so the serialized snapshot is deterministic.
/// </summary>
public static partial class EntityNormalizer
{
    // The source fills unknown values with "Pendiente" — sometimes once per word, e.g. the
    // representative "Pendiente Pendiente". A value made only of that word carries no data.
    [GeneratedRegex(@"^(?:pendiente\s*)+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PlaceholderPattern();

    /// <remarks>Assumes the schema guard has already accepted <paramref name="table"/>'s header.</remarks>
    public static IReadOnlyList<FinancialInstitution> Normalize(CsvTable table)
    {
        var index = table.Header
            .Select((name, position) => (name, position))
            .ToDictionary(x => x.name, x => x.position, StringComparer.Ordinal);

        string? Value(IReadOnlyList<string> row, string field) => Clean(row[index[field]]);

        var entities = new List<FinancialInstitution>(table.Rows.Count);
        var seen = new HashSet<string>(StringComparer.Ordinal);

        for (var r = 0; r < table.Rows.Count; r++)
        {
            var row = table.Rows[r];
            var entity = new FinancialInstitution
            {
                EntityTypeCode = RequiredInt(Value(row, "tipo_entidad"), "tipo_entidad", r),
                EntityCode = RequiredInt(Value(row, "cod_entidad"), "cod_entidad", r),
                LegalName = Value(row, "razon_social")
                            ?? throw new DataIntegrityException($"Row {r + 1} has no razon_social."),
                Address = Value(row, "direccion"),
                CityName = Value(row, "ciudad"),
                TaxId = Value(row, "numeroidentificacion"),
                LegalRepresentativeTitle = Value(row, "nombrepublicocargo"),
                LegalRepresentative = Value(row, "representante_legal"),
                Email = Value(row, "emailprincipal"),
                Website = Value(row, "uripaginaweb"),
            };

            if (!seen.Add(entity.Key))
            {
                throw new DataIntegrityException($"Duplicate entity key {entity.Key} (tipo_entidad:cod_entidad) at row {r + 1}.");
            }

            entities.Add(entity);
        }

        return Sort(entities);
    }

    public static IReadOnlyList<FinancialInstitution> Sort(IEnumerable<FinancialInstitution> entities) =>
        entities.OrderBy(e => e.EntityTypeCode).ThenBy(e => e.EntityCode).ToList();

    public static IReadOnlyList<FinancialInstitution> InScope(IEnumerable<FinancialInstitution> entities) =>
        entities.Where(e => Scope.Contains(e.EntityTypeCode)).ToList();

    internal static string? Clean(string raw)
    {
        var trimmed = raw.Trim();
        return trimmed.Length == 0 || PlaceholderPattern().IsMatch(trimmed) ? null : trimmed;
    }

    private static int RequiredInt(string? value, string field, int row) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : throw new DataIntegrityException($"Row {row + 1}: {field} '{value}' is not a whole number.");
}
