using EditBear.Writing;
using NUnit.Framework;

namespace EditBear.Tests.Writing;

public class ChangeReportTests
{
    [TestCase(true, null, "Verified File.cs")]
    [TestCase(true, "Verification failed", "Unverified File.cs")]
    [TestCase(false, "Replacement failed", "Write failed File.cs")]
    public void WriteDetailsDescribeTheLastCompletedStage(bool replaced, string? error, string expected)
    {
        // Arrange
        var sut = new ChangeReport();
        var root = Environment.CurrentDirectory;
        var outcome = new WriteOutcome { Path = Path.Combine(root, "File.cs"), Error = error, Replaced = replaced };

        // Act
        var lines = sut.WriteDetails(root, [outcome]);

        // Assert
        Assert.That(lines, Is.EqualTo(new[] { expected }));
    }

    [Test]
    public void CompactPathsKeepGapsAndUnrelatedNames()
    {
        // Arrange
        var sut = new ChangeReport();

        // Act
        var paths = sut.Paths(["C3.cs", "C1.cs", "C2.cs", "C5.cs", "C06.cs", "Store.cs"], false, true);

        // Assert
        Assert.That(paths, Is.EqualTo(new[] { "Changed .cs files", "  C{1..3} C5 C06 Store" }));
    }
}
