using System.Text.Json;
using FinancialInstitutions.Ingest.Models;

namespace FinancialInstitutions.Ingest.Source;

/// <summary>The parts of the Socrata view metadata the tool records and checks.</summary>
public sealed record DatasetMetadata(
    string Id,
    string Name,
    string Publisher,
    string? AttributionLink,
    string LicenseId,
    string LicenseName,
    string? LicenseUrl,
    DateTimeOffset? RowsUpdatedAt,
    IReadOnlyList<SourceColumn> Columns)
{
    /// <exception cref="SourceUnavailableException">The body is not the metadata document we expect.</exception>
    public static DatasetMetadata Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            var columns = new List<SourceColumn>();
            foreach (var column in root.GetProperty("columns").EnumerateArray())
            {
                var fieldName = column.GetProperty("fieldName").GetString()!;
                // System columns (":id", ":updated_at", ...) are not part of the published data.
                if (fieldName.StartsWith(':'))
                {
                    continue;
                }

                columns.Add(new SourceColumn(fieldName, column.GetProperty("dataTypeName").GetString()!));
            }

            var license = root.TryGetProperty("license", out var l) ? l : default;

            return new DatasetMetadata(
                Id: root.GetProperty("id").GetString()!,
                Name: CollapseSpaces(root.GetProperty("name").GetString()!),
                Publisher: OptionalString(root, "attribution") ?? "Superintendencia Financiera de Colombia",
                AttributionLink: OptionalString(root, "attributionLink"),
                LicenseId: OptionalString(root, "licenseId") ?? "unknown",
                LicenseName: license.ValueKind == JsonValueKind.Object ? OptionalString(license, "name") ?? "unknown" : "unknown",
                LicenseUrl: license.ValueKind == JsonValueKind.Object ? OptionalString(license, "termsLink") : null,
                RowsUpdatedAt: root.TryGetProperty("rowsUpdatedAt", out var updated) && updated.ValueKind == JsonValueKind.Number
                    ? DateTimeOffset.FromUnixTimeSeconds(updated.GetInt64())
                    : null,
                Columns: columns);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new SourceUnavailableException("The metadata endpoint returned an unexpected document.", ex);
        }
    }

    private static string? OptionalString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static string CollapseSpaces(string value) =>
        string.Join(' ', value.Split(' ', StringSplitOptions.RemoveEmptyEntries));
}
