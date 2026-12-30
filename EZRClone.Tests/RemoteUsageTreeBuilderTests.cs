using EZRClone.Helpers;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace EZRClone.Tests;

[TestClass]
public class RemoteUsageTreeBuilderTests
{
    [TestMethod]
    public void Build_AggregatesSizeOldestNewestAndLargestByDirectory()
    {
        var output = """
            old/a.txt	100	2010-01-01 00:00:00
            old/nested/b.txt	50	2020-01-01 00:00:00
            new/c.txt	1000	2024-06-01 12:00:00
            root.txt	10	2009-12-31 23:00:00
            """;

        var root = RemoteUsageTreeBuilder.Build("EOM:", output);

        Assert.AreEqual("EOM:", root.Name);
        Assert.AreEqual(1160, root.Size);
        Assert.AreEqual(4, root.FileCount);
        Assert.AreEqual("root.txt", root.OldestFilePath);
        Assert.AreEqual("new/c.txt", root.NewestFilePath);
        Assert.AreEqual("new/c.txt", root.LargestFilePath);
        Assert.AreEqual(2, root.Children.Count);
        Assert.AreEqual("new", root.Children[0].Name);
        Assert.AreEqual(1000, root.Children[0].Size);
        Assert.AreEqual("old", root.Children[1].Name);
        Assert.AreEqual(150, root.Children[1].Size);
        Assert.AreEqual("old/a.txt", root.Children[1].OldestFilePath);
        Assert.AreEqual(1, root.Children[1].Children.Count);
        Assert.AreEqual("nested", root.Children[1].Children[0].Name);
        Assert.AreEqual(50, root.Children[1].Children[0].Size);
    }

    [TestMethod]
    public void Build_EmptyOutput_ReturnsEmptyRoot()
    {
        var root = RemoteUsageTreeBuilder.Build("backup:", "");

        Assert.AreEqual(0, root.FileCount);
        Assert.AreEqual(0, root.Size);
        Assert.AreEqual(0, root.Children.Count);
        Assert.IsTrue(root.IsExpanded);
    }
}
