using System.Text.RegularExpressions;

namespace EZRClone.Helpers;

public sealed class RCloneJobRunStats
{
    private static readonly Regex DeletedRegex = new(
        @"Deleted:\s+(\d+)\s+\(files\)(?:,\s+(\d+)\s+\(dirs\))?",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex ChecksRegex = new(
        @"Checks:\s+(\d+)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex ErrorsRegex = new(
        @"Errors:\s+(\d+)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex TransferredRegex = new(
        @"Transferred:\s+([^\r\n]+)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex ElapsedRegex = new(
        @"Elapsed time:\s+([^\r\n]+)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public bool DryRun { get; init; }
    public int? DeletedFiles { get; init; }
    public int? DeletedDirs { get; init; }
    public int? Checks { get; init; }
    public int? Errors { get; init; }
    public string? Transferred { get; init; }
    public string? Elapsed { get; init; }

    public static RCloneJobRunStats Parse(string output, string error, bool dryRun)
    {
        var text = $"{output}{Environment.NewLine}{error}";
        var deleted = DeletedRegex.Match(text);
        var checks = ChecksRegex.Match(text);
        var errors = ErrorsRegex.Match(text);
        var transferred = TransferredRegex.Match(text);
        var elapsed = ElapsedRegex.Match(text);

        var inferredDryRun = dryRun
            || text.Contains("--dry-run", StringComparison.OrdinalIgnoreCase)
            || text.Contains("Skipped delete as --dry-run", StringComparison.OrdinalIgnoreCase)
            || text.Contains("(dry run)", StringComparison.OrdinalIgnoreCase);

        return new RCloneJobRunStats
        {
            DryRun = inferredDryRun,
            DeletedFiles = deleted.Success ? ParseInt(deleted.Groups[1].Value) : null,
            DeletedDirs = deleted.Success && deleted.Groups[2].Success ? ParseInt(deleted.Groups[2].Value) : null,
            Checks = checks.Success ? ParseInt(checks.Groups[1].Value) : null,
            Errors = errors.Success ? ParseInt(errors.Groups[1].Value) : null,
            Transferred = transferred.Success ? transferred.Groups[1].Value.Trim() : null,
            Elapsed = elapsed.Success ? elapsed.Groups[1].Value.Trim() : null
        };
    }

    public string FormatSummary(string jobName, bool success)
    {
        var parts = new List<string>();
        parts.Add(success
            ? (DryRun ? $"Dry-run of '{jobName}' finished." : $"Job '{jobName}' finished.")
            : $"Job '{jobName}' failed.");

        if (DryRun)
            parts.Add("Nothing was changed.");

        if (DeletedFiles is int deletedFiles)
        {
            var dirs = DeletedDirs is int deletedDirs && deletedDirs > 0 ? $", {deletedDirs:N0} dirs" : "";
            parts.Add(DryRun
                ? $"Would delete {deletedFiles:N0} files{dirs}."
                : $"Deleted {deletedFiles:N0} files{dirs}.");
        }

        if (Checks is int checks)
            parts.Add($"Checked {checks:N0}.");

        if (Errors is int errorCount && errorCount > 0)
            parts.Add($"{errorCount:N0} errors.");

        if (!string.IsNullOrWhiteSpace(Transferred))
            parts.Add($"Transferred: {Transferred}");

        if (!string.IsNullOrWhiteSpace(Elapsed))
            parts.Add($"Elapsed {Elapsed}.");

        return string.Join(" ", parts);
    }

    public static string CombineOutput(string output, string error)
    {
        return string.Join(
            Environment.NewLine,
            new[] { output, error }.Where(item => !string.IsNullOrWhiteSpace(item))).Trim();
    }

    public static string TakeTail(string text, int maxChars = 8000)
    {
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;

        var trimmed = text.Trim();
        if (trimmed.Length <= maxChars)
            return trimmed;

        return "..." + trimmed[^maxChars..];
    }

    private static int? ParseInt(string value)
    {
        return int.TryParse(value, out var parsed) ? parsed : null;
    }
}
