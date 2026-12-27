using EditBear.Writing;
using NUnit.Framework;

namespace EditBear.Tests.Writing;

public class LineDiffTests
{
    [TestCase("a\nb\nc\n", "a\nz\nc\n", "@@ -2 +2 @@\n-b\n+z")]
    [TestCase("a\nb\n", "x\na\nb\n", "@@ -0,0 +1 @@\n+x")]
    [TestCase("a\nb\n", "a\nb\nc\nd\n", "@@ -2,0 +3,2 @@\n+c\n+d")]
    [TestCase("a\nb\nc\n", "a\n", "@@ -2,2 +1,0 @@\n-b\n-c")]
    [TestCase("a\nb\nc\nd\n", "a\nx\ny\nc\nz\n", "@@ -2 +2,2 @@\n-b\n+x\n+y\n@@ -4 +5 @@\n-d\n+z")]
    [TestCase("a\nb\nb\n", "a\nx\nb\nb\n", "@@ -1,0 +2 @@\n+x")]
    [TestCase("a\nb\n", "a\n\nb\n", "@@ -1,0 +2 @@\n+")]
    [TestCase(null, "x\ny\n", "@@ -0,0 +1,2 @@\n+x\n+y")]
    [TestCase("a\nb\n", "", "@@ -1,2 +0,0 @@\n-a\n-b")]
    [TestCase("one", "two", "@@ -1 +1 @@\n-one\n\\ No newline at end of file\n+two\n\\ No newline at end of file")]
    [TestCase("a\r\n", "a\n", "@@ -1 +1 @@\n-a␍␊\n+a␊")]
    [TestCase("a\n", "a", "@@ -1 +1 @@\n-a␊\n+a\n\\ No newline at end of file")]
    [TestCase("  a \t\n", "\ta\n", "@@ -1 +1 @@\n-  a␠⇥\n+\ta")]
    [TestCase("a\n", "\u001b[31ma\n", "@@ -1 +1 @@\n-a\n+\\u001B[31ma")]
    [TestCase("a\n", "ab\bc\n", "@@ -1 +1 @@\n-a\n+ab\\u0008c")]
    [TestCase("a\n\nkeep\nb\n", "x\n\na\n\nkeep\nc\n", "@@ -0,0 +1,2 @@\n+x\n+\n@@ -4 +6 @@\n-b\n+c")]
    [TestCase("unchanged\n", "unchanged\n", "")]
    public void ShowsTheChangedLineRanges(string? before, string after, string expected)
    {
        // Arrange
        var change = new SourceChange { Path = "Example.cs", Original = before, Text = after };
        var sut = new LineDiff();

        // Act
        var lines = sut.Lines(change);

        // Assert
        Assert.That(string.Join("\n", lines), Is.EqualTo(expected));
    }
}
