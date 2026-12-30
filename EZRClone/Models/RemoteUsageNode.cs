using System.Collections.ObjectModel;

namespace EZRClone.Models;

public class RemoteUsageNode
{
    public string Name { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public long Size { get; set; }
    public int FileCount { get; set; }
    public DateTime? OldestModTime { get; set; }
    public string? OldestFilePath { get; set; }
    public DateTime? NewestModTime { get; set; }
    public string? NewestFilePath { get; set; }
    public long LargestFileSize { get; set; }
    public string? LargestFilePath { get; set; }
    public bool IsExpanded { get; set; }
    public ObservableCollection<RemoteUsageNode> Children { get; } = new();

    public string DisplaySize => RemoteItem.FormatSize(Size);
    public string DisplayFileCount => $"{FileCount:N0}";
    public string DisplayOldest => OldestModTime?.ToString("g") ?? "";
    public string DisplayNewest => NewestModTime?.ToString("g") ?? "";
    public string DisplayLargestSize => LargestFileSize > 0 ? RemoteItem.FormatSize(LargestFileSize) : "";
    public string DisplayOldestFile => FileName(OldestFilePath);
    public string DisplayNewestFile => FileName(NewestFilePath);
    public string DisplayLargestFile => FileName(LargestFilePath);

    private static string FileName(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return string.Empty;

        var slash = path.LastIndexOf('/');
        return slash >= 0 ? path[(slash + 1)..] : path;
    }
}
