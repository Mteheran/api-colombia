using FinancialInstitutions.Ingest;
using FinancialInstitutions.Ingest.Source;

// Usage:
//   dotnet run --project tools/FinancialInstitutions.Ingest -- [--repo-root <dir>] [--summary <file>] [--bootstrap] [--dry-run]
//
// Exit codes: 0 no change · 10 changed · 20 schema change · 30 source failure · 1 error.

const string usage = """
    FinancialInstitutions.Ingest: refresh the SFC "entidades vigiladas" snapshot (datos.gov.co sr9n-792w).

    Options:
      --repo-root <dir>   Repository root (default: nearest parent directory containing .git)
      --summary <file>    Also write the markdown summary to this file (PR / issue body)
      --bootstrap         Allow creating the first snapshot when none exists
      --dry-run           Fetch, check and diff, but write nothing
      --help              Show this help

    Environment:
      SOCRATA_APP_TOKEN   Optional Socrata app token (raises rate limits)

    Exit codes: 0 no change, 10 changed, 20 schema change, 30 source failure, 1 error.
    """;

string? repoRoot = null;
string? summaryPath = null;
var bootstrap = false;
var dryRun = false;

for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--repo-root" when i + 1 < args.Length:
            repoRoot = args[++i];
            break;
        case "--summary" when i + 1 < args.Length:
            summaryPath = args[++i];
            break;
        case "--bootstrap":
            bootstrap = true;
            break;
        case "--dry-run":
            dryRun = true;
            break;
        case "--help" or "-h":
            Console.WriteLine(usage);
            return 0;
        default:
            Console.Error.WriteLine($"Unknown or incomplete argument: {args[i]}\n");
            Console.Error.WriteLine(usage);
            return (int)IngestOutcome.Error;
    }
}

repoRoot ??= FindRepoRoot(Directory.GetCurrentDirectory());
if (repoRoot is null)
{
    Console.Error.WriteLine("Could not find the repository root; pass --repo-root.");
    return (int)IngestOutcome.Error;
}

using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
http.DefaultRequestHeaders.UserAgent.ParseAdd("api-colombia-financial-institutions-ingest/1.0 (+https://github.com/Mteheran/api-colombia)");

var client = new SocrataClient(http, Environment.GetEnvironmentVariable(SourceInfo.AppTokenEnvironmentVariable));
var runner = new IngestRunner(client, TimeProvider.System);

IngestResult result;
try
{
    result = await runner.RunAsync(new IngestOptions(Path.GetFullPath(repoRoot), bootstrap, dryRun));
}
catch (Exception ex)
{
    result = new IngestResult(IngestOutcome.Error, $"## SFC supervised entities: unexpected error\n\n```\n{ex}\n```\n");
}

Console.WriteLine(result.Summary);
Console.WriteLine($"Outcome: {result.Outcome} (exit {(int)result.Outcome}){(dryRun ? " [dry run: nothing written]" : "")}");

if (summaryPath is not null)
{
    await File.WriteAllTextAsync(summaryPath, result.Summary);
}

if (Environment.GetEnvironmentVariable("GITHUB_STEP_SUMMARY") is { Length: > 0 } stepSummary)
{
    await File.AppendAllTextAsync(stepSummary, result.Summary + "\n");
}

if (Environment.GetEnvironmentVariable("GITHUB_OUTPUT") is { Length: > 0 } output)
{
    await File.AppendAllTextAsync(output, $"outcome={result.Outcome.ToString().ToLowerInvariant()}\n");
}

return (int)result.Outcome;

static string? FindRepoRoot(string start)
{
    for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
    {
        if (Directory.Exists(Path.Combine(dir.FullName, ".git")) || File.Exists(Path.Combine(dir.FullName, ".git")))
        {
            return dir.FullName;
        }
    }

    return null;
}
