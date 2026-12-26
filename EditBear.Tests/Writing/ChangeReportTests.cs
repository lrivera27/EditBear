using EditBear.Writing;
using NUnit.Framework;

namespace EditBear.Tests.Writing;

public class ChangeReportTests
{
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
