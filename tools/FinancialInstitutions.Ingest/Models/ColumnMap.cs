namespace FinancialInstitutions.Ingest.Models;

/// <summary>A source column as the Socrata metadata describes it.</summary>
public sealed record SourceColumn(string FieldName, string DataType);

/// <summary>A source column together with the English property it is normalized into.</summary>
public sealed record ColumnMapping(string SourceField, string SourceType, string Property);

/// <summary>
/// The schema the tool expects from <c>sr9n-792w</c>, and how each Spanish source column maps to an
/// English property of <see cref="FinancialInstitution"/>. This is the baseline the schema guard
/// compares the live source against: if the source adds, removes, renames or retypes a column, the run
/// fails and a maintainer updates this map (a reviewed code change) before data flows again.
/// </summary>
public static class ColumnMap
{
    public const string Number = "number";
    public const string Text = "text";

    public static readonly IReadOnlyList<ColumnMapping> Columns =
    [
        new("tipo_entidad", Number, "entityTypeCode"),
        new("cod_entidad", Number, "entityCode"),
        new("razon_social", Text, "legalName"),
        new("direccion", Text, "address"),
        new("ciudad", Text, "cityName"),
        new("numeroidentificacion", Number, "taxId"),
        new("nombrepublicocargo", Text, "legalRepresentativeTitle"),
        new("representante_legal", Text, "legalRepresentative"),
        new("emailprincipal", Text, "email"),
        new("uripaginaweb", Text, "website"),
    ];

    public static IReadOnlyList<SourceColumn> ExpectedSchema { get; } =
        Columns.Select(c => new SourceColumn(c.SourceField, c.SourceType)).ToList();
}
