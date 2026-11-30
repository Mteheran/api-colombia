using System.Globalization;
using FinancialInstitutions.Ingest.Models;
using FinancialInstitutions.Ingest.Parsing;

namespace FinancialInstitutions.Ingest.Guards;

/// <summary>
/// Fails the run when the source's shape no longer matches <see cref="ColumnMap"/>: columns added,
/// removed or renamed (a rename shows up as one removed plus one added), a declared type changed,
/// the CSV header disagreeing with the metadata, or a "number" column carrying a non-numeric value.
/// </summary>
public static class SchemaGuard
{
    public static IReadOnlyList<string> Check(
        IReadOnlyList<SourceColumn> expected,
        IReadOnlyList<SourceColumn> metadataColumns,
        CsvTable table)
    {
        var problems = new List<string>();

        var expectedByName = expected.ToDictionary(c => c.FieldName, StringComparer.Ordinal);
        var actualByName = new Dictionary<string, SourceColumn>(StringComparer.Ordinal);
        foreach (var column in metadataColumns)
        {
            if (!actualByName.TryAdd(column.FieldName, column))
            {
                problems.Add($"Column `{column.FieldName}` appears more than once in the metadata.");
            }
        }

        foreach (var column in expected.Where(c => !actualByName.ContainsKey(c.FieldName)))
        {
            problems.Add($"Column removed or renamed: `{column.FieldName}` ({column.DataType}) is no longer published.");
        }

        foreach (var column in metadataColumns.Where(c => !expectedByName.ContainsKey(c.FieldName)))
        {
            problems.Add($"Column added: `{column.FieldName}` ({column.DataType}) is not in the expected schema.");
        }

        foreach (var column in metadataColumns)
        {
            if (expectedByName.TryGetValue(column.FieldName, out var exp) &&
                !string.Equals(exp.DataType, column.DataType, StringComparison.Ordinal))
            {
                problems.Add($"Column type changed: `{column.FieldName}` was `{exp.DataType}`, now `{column.DataType}`.");
            }
        }

        var header = table.Header.ToHashSet(StringComparer.Ordinal);
        var declared = metadataColumns.Select(c => c.FieldName).ToHashSet(StringComparer.Ordinal);
        if (!header.SetEquals(declared) || header.Count != table.Header.Count)
        {
            problems.Add(
                $"CSV header [{string.Join(", ", table.Header)}] does not match the metadata columns [{string.Join(", ", declared.Order(StringComparer.Ordinal))}].");
        }

        if (problems.Count == 0)
        {
            problems.AddRange(CheckNumberValues(expected, table));
        }

        return problems;
    }

    private static IEnumerable<string> CheckNumberValues(IReadOnlyList<SourceColumn> expected, CsvTable table)
    {
        var positions = table.Header.Select((name, i) => (name, i)).ToDictionary(x => x.name, x => x.i, StringComparer.Ordinal);

        foreach (var column in expected.Where(c => c.DataType == ColumnMap.Number))
        {
            var position = positions[column.FieldName];
            var bad = table.Rows
                .Select((row, r) => (value: row[position].Trim(), r))
                .Where(x => x.value.Length > 0 && !decimal.TryParse(x.value, NumberStyles.Number, CultureInfo.InvariantCulture, out _))
                .ToList();

            if (bad.Count > 0)
            {
                var sample = string.Join(", ", bad.Take(3).Select(x => $"row {x.r + 1}: '{x.value}'"));
                yield return $"Column type changed: `{column.FieldName}` is declared `number` but has {bad.Count} non-numeric value(s) ({sample}).";
            }
        }
    }
}
