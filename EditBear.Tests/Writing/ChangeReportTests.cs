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

    [TestCase(true, "Would change .cs files")]
    [TestCase(false, "Changed .cs files")]
    public void PaddedAndUnpaddedNamesWithTheSameNumberStayExplicit(bool preview, string header)
    {
        // Arrange
        var sut = new ChangeReport();
        List<string> files = ["Order9Part.cs", "Order2Part.cs", "Order3Part.cs", "Order1Part.cs", "Order01Part.cs"];

        // Act
        var lines = sut.Paths(files, preview, true);

        // Assert
        Assert.That(lines, Is.EqualTo(new[] { header, "  Order9Part Order2Part Order3Part Order1Part Order01Part" }));
    }

    [Test]
    public void DistinctPaddedNameKeepsItsPlaceAheadOfAnotherSeries()
    {
        // Arrange
        var sut = new ChangeReport();

        // Act
        var lines = sut.Paths(["C06.cs", "Store.cs", "C1.cs", "C2.cs", "C3.cs"], false, true);

        // Assert
        Assert.That(lines, Is.EqualTo(new[] { "Changed .cs files", "  C06 Store C{1..3}" }));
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
