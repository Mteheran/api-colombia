using System.Text;
using FinancialInstitutions.Ingest.Models;
using FinancialInstitutions.Ingest.Source;

namespace FinancialInstitutions.Ingest.Snapshot;

/// <summary>
/// Renders the markdown used as the data-refresh PR body (and the failure issue body). In-scope
/// changes — banks, financing companies, SEDPEs — come first; the rest of the supervised entities
/// follow. Output is capped below GitHub's 65,536-character body limit.
/// </summary>
public static class ChangeSummaryWriter
{
    public const int MaxLength = 60_000;

    public static string Changed(ChangeSet changes, SnapshotMetadata previous, SnapshotMetadata current)
    {
        var sb = new StringBuilder();
        sb.AppendLine("## SFC supervised entities: data refresh");
        sb.AppendLine();
        AppendProvenance(sb, current);
        sb.AppendLine();
        AppendCounts(sb, previous.RowCounts, current.RowCounts);

        var inScope = Filter(changes, inScope: true);
        var other = Filter(changes, inScope: false);

        sb.AppendLine();
        sb.AppendLine("### In scope (banks, financing companies, SEDPEs)");
        sb.AppendLine();
        AppendChanges(sb, inScope);

        sb.AppendLine();
        sb.AppendLine("### Other supervised entities");
        sb.AppendLine();
        AppendChanges(sb, other);

        if (changes.RawChanged && !changes.HasEntityChanges)
        {
            sb.AppendLine();
            sb.AppendLine("> `raw.csv` changed byte-for-byte but no normalized value changed (e.g. whitespace the normalizer trims). The snapshot is updated so `raw.csv` and its SHA-256 match the source.");
        }

        AppendFooter(sb);
        return Cap(sb.ToString());
    }

    public static string Bootstrap(SnapshotMetadata current)
    {
        var sb = new StringBuilder();
        sb.AppendLine("## SFC supervised entities: initial snapshot");
        sb.AppendLine();
        AppendProvenance(sb, current);
        sb.AppendLine();
        AppendCounts(sb, null, current.RowCounts);
        AppendFooter(sb);
        return sb.ToString();
    }

    public static string NoChange(SnapshotMetadata previous, DateTimeOffset checkedAt, DateTimeOffset? sourceRowsUpdatedAt)
    {
        var sb = new StringBuilder();
        sb.AppendLine("## SFC supervised entities: no change");
        sb.AppendLine();
        sb.AppendLine($"Checked at {SnapshotSerializer.Format(checkedAt)}; source last updated {FormatOptional(sourceRowsUpdatedAt)}.");
        sb.AppendLine($"The data is identical to the committed snapshot (retrieved {SnapshotSerializer.Format(previous.RetrievedAt)}, SHA-256 `{previous.RawSha256}`). Nothing was written.");
        return sb.ToString();
    }

    public static string Failure(string title, IEnumerable<string> problems, DateTimeOffset checkedAt, string guidance)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"## SFC supervised entities: {title}");
        sb.AppendLine();
        sb.AppendLine($"Run at {SnapshotSerializer.Format(checkedAt)} against [{SourceInfo.DatasetId}]({SourceInfo.PageUrl}). **Nothing was written; the committed snapshot is unchanged.**");
        sb.AppendLine();
        foreach (var problem in problems)
        {
            sb.AppendLine($"- {problem}");
        }

        sb.AppendLine();
        sb.AppendLine(guidance);
        return Cap(sb.ToString());
    }

    private static void AppendProvenance(StringBuilder sb, SnapshotMetadata m)
    {
        sb.AppendLine($"Source: [{m.DatasetName}]({m.SourceUrls.Page}) (`{m.DatasetId}`), published by {m.Publisher} under {m.License.Name}.");
        sb.AppendLine($"Source last updated {FormatOptional(m.SourceRowsUpdatedAt)}; retrieved {SnapshotSerializer.Format(m.RetrievedAt)}; raw SHA-256 `{m.RawSha256}`.");
    }

    private static void AppendCounts(StringBuilder sb, SnapshotRowCounts? before, SnapshotRowCounts after)
    {
        sb.AppendLine("| Entity type | " + (before is null ? "" : "Before | ") + "Now |");
        sb.AppendLine("|---|" + (before is null ? "" : "---:|") + "---:|");
        foreach (var type in Scope.EntityTypes)
        {
            var now = after.InScopeByEntityType.GetValueOrDefault(type.Code);
            var label = $"{type.NameEn} (`{type.Code}`)";
            sb.AppendLine(before is null
                ? $"| {label} | {now} |"
                : $"| {label} | {before.InScopeByEntityType.GetValueOrDefault(type.Code)} | {now} |");
        }

        sb.AppendLine(before is null
            ? $"| **In scope** | **{after.InScope}** |"
            : $"| **In scope** | **{before.InScope}** | **{after.InScope}** |");
        sb.AppendLine(before is null
            ? $"| All supervised entities | {after.Total} |"
            : $"| All supervised entities | {before.Total} | {after.Total} |");
    }

    private static ChangeSet Filter(ChangeSet changes, bool inScope) => new(
        changes.Added.Where(e => Scope.Contains(e.EntityTypeCode) == inScope).ToList(),
        changes.Removed.Where(e => Scope.Contains(e.EntityTypeCode) == inScope).ToList(),
        changes.Changed.Where(c => Scope.Contains(c.After.EntityTypeCode) == inScope).ToList(),
        RawChanged: false);

    private static void AppendChanges(StringBuilder sb, ChangeSet changes)
    {
        if (!changes.HasEntityChanges)
        {
            sb.AppendLine("No changes.");
            return;
        }

        AppendEntityTable(sb, $"Added ({changes.Added.Count})", changes.Added);
        AppendEntityTable(sb, $"Removed ({changes.Removed.Count})", changes.Removed);

        if (changes.Changed.Count > 0)
        {
            sb.AppendLine($"**Changed ({changes.Changed.Count})**");
            sb.AppendLine();
            foreach (var change in changes.Changed)
            {
                sb.AppendLine($"- `{change.Key}` {Cell(change.After.LegalName)}");
                foreach (var field in change.Fields)
                {
                    sb.AppendLine($"  - `{field.Property}`: {Value(field.OldValue)} → {Value(field.NewValue)}");
                }
            }

            sb.AppendLine();
        }
    }

    private static void AppendEntityTable(StringBuilder sb, string heading, IReadOnlyList<FinancialInstitution> entities)
    {
        if (entities.Count == 0)
        {
            return;
        }

        sb.AppendLine($"**{heading}**");
        sb.AppendLine();
        sb.AppendLine("| Type | Code | Legal name | City | Tax id |");
        sb.AppendLine("|---:|---:|---|---|---|");
        foreach (var e in entities)
        {
            sb.AppendLine($"| {e.EntityTypeCode} | {e.EntityCode} | {Cell(e.LegalName)} | {Cell(e.CityName)} | {Cell(e.TaxId)} |");
        }

        sb.AppendLine();
    }

    private static void AppendFooter(StringBuilder sb)
    {
        sb.AppendLine();
        sb.AppendLine("---");
        sb.AppendLine("Generated by `tools/FinancialInstitutions.Ingest`. Data under `data/` is licensed CC BY-SA 4.0; see `NOTICE` and `data/LICENSING.md`.");
    }

    internal static string Cell(string? value) =>
        value is null ? "—" : value.Replace("\\", "\\\\").Replace("|", "\\|").Replace("\r", " ").Replace("\n", " ");

    private static string Value(string? value) => value is null ? "_(empty)_" : $"`{value.Replace("`", "'")}`";

    private static string FormatOptional(DateTimeOffset? value) => value is { } v ? SnapshotSerializer.Format(v) : "unknown";

    internal static string Cap(string markdown)
    {
        if (markdown.Length <= MaxLength)
        {
            return markdown;
        }

        const string note = "\n\n> Summary truncated to fit the GitHub body limit. See the diff of `data/sources/sfc-entidades-vigiladas/entities.json` for the full list.\n";
        var cut = markdown.LastIndexOf('\n', MaxLength - note.Length);
        return markdown[..(cut > 0 ? cut : MaxLength - note.Length)] + note;
    }
}
