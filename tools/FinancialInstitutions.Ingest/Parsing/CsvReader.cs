using System.Text;

namespace FinancialInstitutions.Ingest.Parsing;

public sealed record CsvTable(IReadOnlyList<string> Header, IReadOnlyList<IReadOnlyList<string>> Rows);

public sealed class CsvFormatException(string message) : Exception(message);

/// <summary>
/// Minimal RFC 4180 reader: comma-separated, double-quote quoting with <c>""</c> escapes, quoted
/// fields may contain commas and line breaks, rows end in LF or CRLF, a UTF-8 BOM is ignored.
/// Every row must have as many fields as the header.
/// </summary>
public static class CsvReader
{
    public static CsvTable Parse(byte[] bytes)
    {
        var text = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(bytes);
        if (text.Length > 0 && text[0] == '﻿')
        {
            text = text[1..];
        }

        var records = ReadRecords(text);
        if (records.Count == 0)
        {
            throw new CsvFormatException("The CSV has no header row.");
        }

        var header = records[0];
        for (var i = 1; i < records.Count; i++)
        {
            if (records[i].Count != header.Count)
            {
                throw new CsvFormatException($"Row {i} has {records[i].Count} fields; the header has {header.Count}.");
            }
        }

        return new CsvTable(header, records.Skip(1).ToList());
    }

    private static List<IReadOnlyList<string>> ReadRecords(string text)
    {
        var records = new List<IReadOnlyList<string>>();
        var record = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;
        var fieldStarted = false;
        var i = 0;

        while (i < text.Length)
        {
            var c = text[i];

            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"')
                    {
                        field.Append('"');
                        i += 2;
                        continue;
                    }

                    inQuotes = false;
                    i++;
                    continue;
                }

                field.Append(c);
                i++;
                continue;
            }

            switch (c)
            {
                case '"' when field.Length == 0:
                    inQuotes = true;
                    fieldStarted = true;
                    i++;
                    break;
                case '"':
                    throw new CsvFormatException($"Unexpected quote inside an unquoted field near record {records.Count + 1}.");
                case ',':
                    record.Add(field.ToString());
                    field.Clear();
                    fieldStarted = true;
                    i++;
                    break;
                case '\r' or '\n':
                    record.Add(field.ToString());
                    field.Clear();
                    records.Add(record);
                    record = [];
                    fieldStarted = false;
                    i += c == '\r' && i + 1 < text.Length && text[i + 1] == '\n' ? 2 : 1;
                    break;
                default:
                    field.Append(c);
                    fieldStarted = true;
                    i++;
                    break;
            }
        }

        if (inQuotes)
        {
            throw new CsvFormatException("The CSV ends inside a quoted field (truncated payload?).");
        }

        if (fieldStarted || field.Length > 0 || record.Count > 0)
        {
            record.Add(field.ToString());
            records.Add(record);
        }

        return records;
    }
}
