using EditBear.Discovery;
using NUnit.Framework;

namespace EditBear.Tests.Discovery.Find;

public class FindClassUseCaseTests
{
    [TestCase("class Customer { }", 1)]
    [TestCase("// class Customer\nclass Customer<T> { }", 2)]
    [TestCase("class Outer {\n class Customer { } }", 2)]
    [TestCase("partial class Customer { }\npartial class Customer { }", 1, 2)]
    [TestCase("class customer { } class CustomerOrder { }")]
    [TestCase("interface Customer { } // class Customer")]
    public void ReturnsExactDeclarationLinesInSourceOrder(string source, params int[] expectedLines)
    {
        // Arrange
        var sut = new FindClassUseCase();

        // Act
        var lines = sut.Execute(source, "Customer");

        // Assert
        Assert.That(lines, Is.EqualTo(expectedLines));
    }
}
