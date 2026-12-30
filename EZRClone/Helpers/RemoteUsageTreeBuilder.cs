using System.Globalization;
using EZRClone.Models;

namespace EZRClone.Helpers;

public static class RemoteUsageTreeBuilder
{
    public static RemoteUsageNode Build(string rootLabel, string lsfOutput)
    {
        var root = new RemoteUsageNode
        {
            Name = rootLabel,
            Path = string.Empty,
            IsExpanded = true
        };

        if (string.IsNullOrWhiteSpace(lsfOutput))
            return root;

        foreach (var rawLine in lsfOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var line = rawLine.TrimEnd('\r');
            var parts = line.Split('\t');
            if (parts.Length < 1)
                continue;

            var relativePath = parts[0].Trim().Replace('\\', '/').Trim('/');
            if (string.IsNullOrEmpty(relativePath) || relativePath.EndsWith('/'))
                continue;

            long size = 0;
            if (parts.Length >= 2 && long.TryParse(parts[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedSize) && parsedSize > 0)
                size = parsedSize;

            DateTime? modTime = null;
            if (parts.Length >= 3 &&
                DateTime.TryParse(parts[2].Trim(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedTime))
            {
                modTime = parsedTime;
            }

            AddFile(root, relativePath, size, modTime);
        }

        SortChildrenBySize(root);
        return root;
    }

    private static void AddFile(RemoteUsageNode root, string relativePath, long size, DateTime? modTime)
    {
        ApplyFileStats(root, relativePath, size, modTime);

        var segments = relativePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length < 2)
            return;

        var node = root;
        var accumulated = string.Empty;
        for (var i = 0; i < segments.Length - 1; i++)
        {
            accumulated = string.IsNullOrEmpty(accumulated)
                ? segments[i]
                : $"{accumulated}/{segments[i]}";
            node = GetOrAddChild(node, segments[i], accumulated);
            ApplyFileStats(node, relativePath, size, modTime);
        }
    }

    private static RemoteUsageNode GetOrAddChild(RemoteUsageNode parent, string name, string path)
    {
        var existing = parent.Children.FirstOrDefault(child =>
            string.Equals(child.Name, name, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
            return existing;

        var created = new RemoteUsageNode
        {
            Name = name,
            Path = path
        };
        parent.Children.Add(created);
        return created;
    }

    private static void ApplyFileStats(RemoteUsageNode node, string relativePath, long size, DateTime? modTime)
    {
        node.Size += size;
        node.FileCount++;

        if (modTime is DateTime time)
        {
            if (node.OldestModTime is null || time < node.OldestModTime)
            {
                node.OldestModTime = time;
                node.OldestFilePath = relativePath;
            }

            if (node.NewestModTime is null || time > node.NewestModTime)
            {
                node.NewestModTime = time;
                node.NewestFilePath = relativePath;
            }
        }

        if (size > node.LargestFileSize)
        {
            node.LargestFileSize = size;
            node.LargestFilePath = relativePath;
        }
    }

    private static void SortChildrenBySize(RemoteUsageNode node)
    {
        var ordered = node.Children
            .OrderByDescending(child => child.Size)
            .ThenBy(child => child.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        node.Children.Clear();
        foreach (var child in ordered)
        {
            SortChildrenBySize(child);
            node.Children.Add(child);
        }
    }
}
