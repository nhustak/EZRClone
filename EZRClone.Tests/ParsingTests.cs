using EZRClone.Helpers;
using EZRClone.Models;
using EZRClone.ViewModels;
using HotCoreUtility.RClone;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace EZRClone.Tests;

[TestClass]
public class ParsingTests
{
    [TestMethod]
    public void BuildRCloneArgs_IncludesDryRunAndRemotePaths()
    {
        var job = new RCloneJob
        {
            Operation = RCloneOperation.Sync,
            SourceIsRemote = true,
            SourceRemoteName = "EOM",
            SourcePath = "source",
            DestinationPath = "C:\\Target",
            Transfers = 6,
            DryRun = true,
            IncludePatterns = ["*.zip"]
        };

        var args = JobsViewModel.BuildRCloneArgs(job, effectiveDryRun: true);

        Assert.AreEqual("sync", args[0]);
        CollectionAssert.Contains(args, "EOM:source");
        CollectionAssert.Contains(args, "C:\\Target");
        CollectionAssert.Contains(args, "--include");
        CollectionAssert.Contains(args, "*.zip");
        CollectionAssert.Contains(args, "--dry-run");
    }

    [TestMethod]
    public void BuildRCloneArgs_DeleteIncludesMinAgeExtraFlagsAndDryRun()
    {
        var job = new RCloneJob
        {
            Operation = RCloneOperation.Delete,
            SourceIsRemote = true,
            SourceRemoteName = "BB",
            SourcePath = "CQC-Backup/SQL",
            MinAge = "30d",
            ExtraFlags = ["--b2-hard-delete"],
            Verbosity = RCloneVerbosity.Verbose
        };

        var args = JobsViewModel.BuildRCloneArgs(job, effectiveDryRun: true);

        CollectionAssert.AreEqual(
            new[] { "delete", "BB:CQC-Backup/SQL", "--min-age", "30d", "--dry-run", "--b2-hard-delete", "-v" },
            args);
    }

    [TestMethod]
    public void BuildRCloneArgs_DeleteWithoutDryRunOmitsDryRunFlag()
    {
        var job = new RCloneJob
        {
            Operation = RCloneOperation.Delete,
            SourceIsRemote = true,
            SourceRemoteName = "BB",
            SourcePath = "CQC-SureCourt",
            MinAge = "30d",
            ExtraFlags = ["--b2-hard-delete"]
        };

        var args = JobsViewModel.BuildRCloneArgs(job, effectiveDryRun: false);

        CollectionAssert.DoesNotContain(args, "--dry-run");
        CollectionAssert.Contains(args, "--b2-hard-delete");
        CollectionAssert.Contains(args, "--min-age");
        CollectionAssert.Contains(args, "30d");
    }

    [TestMethod]
    public void ParseRunStats_ReadsDeletedCountsAndDryRun()
    {
        var error = """
            Transferred:   	          0 B / 0 B, -, 0 B/s, ETA -
            Checks:               128 / 128, 100%
            Deleted:               12 (files), 3 (dirs)
            Elapsed time:         5.2s
            NOTICE: file.bak: Skipped delete as --dry-run is set
            """;

        var stats = RCloneJobRunStats.Parse("", error, dryRun: false);

        Assert.IsTrue(stats.DryRun);
        Assert.AreEqual(12, stats.DeletedFiles);
        Assert.AreEqual(3, stats.DeletedDirs);
        Assert.AreEqual(128, stats.Checks);
        StringAssert.Contains(stats.FormatSummary("My30DayClean", true), "Would delete 12 files, 3 dirs.");
        StringAssert.Contains(stats.FormatSummary("My30DayClean", true), "Nothing was changed.");
    }

    [TestMethod]
    public void OperationOptions_Merge_PrefersOverridesAndAppendsExtraFlags()
    {
        var defaults = new RCloneOperationOptions
        {
            Transfers = 4,
            Checkers = 8,
            ExtraFlagsText = "--ignore-existing"
        };
        var overrides = new RCloneOperationOptions
        {
            Transfers = 12,
            ExtraFlagsText = "--bwlimit 50M"
        };

        var merged = RCloneOperationOptions.Merge(defaults, overrides);

        Assert.AreEqual(12, merged.Transfers);
        Assert.AreEqual(8, merged.Checkers);
        CollectionAssert.AreEqual(
            new[] { "--ignore-existing", "--bwlimit", "50M" },
            merged.GetExtraFlags().ToArray());
    }

    [TestMethod]
    public void ParseSearchOutput_ParsesDirectoriesAndFiles()
    {
        var items = SearchViewModel.ParseSearchOutput("""
            docs/readme.txt	128	2026-04-09 10:15:00
            folder/	-1	2026-04-09 10:16:00
            """);

        Assert.AreEqual(2, items.Count);
        Assert.IsFalse(items[0].IsDirectory);
        Assert.AreEqual("readme.txt", items[0].Name);
        Assert.IsTrue(items[1].IsDirectory);
    }

    [TestMethod]
    public void ParseLsfOutput_SortsDirectoriesBeforeFiles()
    {
        var items = BrowseViewModel.ParseLsfOutput("""
            z-last.txt	45	2026-04-09 10:16:00	inode/file
            alpha/	-1	2026-04-09 10:15:00	inode/directory
            """, "");

        Assert.AreEqual(2, items.Count);
        Assert.IsTrue(items[0].IsDirectory);
        Assert.AreEqual("alpha", items[0].Name);
        Assert.AreEqual("z-last.txt", items[1].Name);
    }
}
