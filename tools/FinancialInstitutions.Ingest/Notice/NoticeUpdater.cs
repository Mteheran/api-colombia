using System.Text;

namespace FinancialInstitutions.Ingest.Notice;

public sealed class NoticeFormatException(string message) : Exception(message);

/// <summary>
/// Rewrites the date lines of one source's entry in the repository <c>NOTICE</c> file. Only the
/// text between the marker comments is touched, so the rest of the file stays hand-maintained:
/// <code>
/// &lt;!-- BEGIN sfc-entidades-vigiladas dates --&gt;
/// Source last updated: 2026-11-27T13:00:04Z
/// Last retrieved:      2026-11-29T21:40:00Z
/// &lt;!-- END sfc-entidades-vigiladas dates --&gt;
/// </code>
/// </summary>
public static class NoticeUpdater
{
    public static string BeginMarker(string slug) => $"<!-- BEGIN {slug} dates";
    public static string EndMarker(string slug) => $"<!-- END {slug} dates";

    public static string Update(string notice, string slug, string sourceLastUpdated, string lastRetrieved)
    {
        var newline = notice.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var begin = notice.IndexOf(BeginMarker(slug), StringComparison.Ordinal);
        var end = notice.IndexOf(EndMarker(slug), StringComparison.Ordinal);

        if (begin < 0 || end < 0 || end < begin)
        {
            throw new NoticeFormatException(
                $"NOTICE is missing the '{BeginMarker(slug)} -->' / '{EndMarker(slug)} -->' markers for {slug}.");
        }

        var contentStart = notice.IndexOf('\n', begin);
        if (contentStart < 0 || contentStart > end)
        {
            throw new NoticeFormatException($"The {slug} BEGIN marker must be on its own line.");
        }

        contentStart++;

        var block = new StringBuilder()
            .Append("Source last updated: ").Append(sourceLastUpdated).Append(newline)
            .Append("Last retrieved:      ").Append(lastRetrieved).Append(newline)
            .ToString();

        return notice[..contentStart] + block + notice[end..];
    }
}
