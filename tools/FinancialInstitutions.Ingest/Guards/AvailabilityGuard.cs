using System.Text;
using FinancialInstitutions.Ingest.Models;

namespace FinancialInstitutions.Ingest.Guards;

/// <summary>
/// Protects the committed snapshot from a bad fetch. The checks split in two: <see cref="CheckPayload"/>
/// runs on the raw bytes before parsing (empty body, HTML error page, wrong media type), and
/// <see cref="CheckCounts"/> runs on the parsed rows (row count disagreeing with the source's own
/// count, or a drop large enough to suggest a truncated or partial publication).
/// </summary>
public static class AvailabilityGuard
{
    /// <summary>A total drop larger than this share of the previous snapshot fails the run.</summary>
    public const double MaxTotalDropRatio = 0.10;

    /// <summary>A drop larger than this share within any in-scope entity type fails the run.</summary>
    public const double MaxScopeTypeDropRatio = 0.25;

    public static IReadOnlyList<string> CheckPayload(byte[] rawCsv, string? contentType)
    {
        var problems = new List<string>();

        if (rawCsv.Length == 0)
        {
            problems.Add("The CSV response is empty.");
            return problems;
        }

        var head = Encoding.UTF8.GetString(rawCsv, 0, Math.Min(rawCsv.Length, 256)).TrimStart('﻿', ' ', '\r', '\n', '\t');
        if (head.StartsWith('<'))
        {
            problems.Add("The CSV response looks like an HTML/XML page, not CSV.");
        }

        if (contentType is not null && !contentType.Contains("csv", StringComparison.OrdinalIgnoreCase))
        {
            problems.Add($"The CSV response has media type `{contentType}`, expected `text/csv`.");
        }

        return problems;
    }

    public static IReadOnlyList<string> CheckCounts(
        IReadOnlyCollection<FinancialInstitution> current,
        long reportedRowCount,
        IReadOnlyCollection<FinancialInstitution>? previous)
    {
        var problems = new List<string>();

        if (current.Count == 0)
        {
            problems.Add("The CSV has a header but no rows.");
            return problems;
        }

        if (current.Count != reportedRowCount)
        {
            problems.Add($"The CSV has {current.Count} rows but the source reports {reportedRowCount} (truncated or inconsistent response).");
        }

        if (previous is null || previous.Count == 0)
        {
            return problems;
        }

        var totalDrop = 1.0 - (double)current.Count / previous.Count;
        if (totalDrop > MaxTotalDropRatio)
        {
            problems.Add($"Row count fell from {previous.Count} to {current.Count} ({totalDrop:P0}), more than the {MaxTotalDropRatio:P0} allowed.");
        }

        foreach (var type in Scope.EntityTypes)
        {
            var before = previous.Count(e => e.EntityTypeCode == type.Code);
            var after = current.Count(e => e.EntityTypeCode == type.Code);
            if (before == 0)
            {
                continue;
            }

            var drop = 1.0 - (double)after / before;
            if (after == 0 || drop > MaxScopeTypeDropRatio)
            {
                problems.Add($"{type.NameEn} (type {type.Code}) fell from {before} to {after} entities, more than the {MaxScopeTypeDropRatio:P0} allowed.");
            }
        }

        return problems;
    }
}
