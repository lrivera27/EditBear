using EditBear.Discovery;
using EditBear.Discovery.Symbols;
using NUnit.Framework;

namespace EditBear.Tests.Discovery.Symbols;

public class LookupRequestTests
{
    [TestCase("find", "Store", SourceScope.Workspace)]
    [TestCase("callers", "Load", SourceScope.Workspace)]
    [TestCase("callers", "Store.Load", SourceScope.Checkout)]
    public void SearchesUseTheSuppliedRootAndLimitBoundLookupsToOneCheckout(
        string verb,
        string selector,
        SourceScope expectedScope)
    {
        // Arrange
        var sut = new ParseLookupUseCase([]);

        // Act
        var result = sut.Execute([verb, selector, "src"]);

        // Assert
        Assert.That(result, Is.TypeOf<Result<LookupRequest>.Success>());
        var request = ((Result<LookupRequest>.Success)result).Value;
        Assert.That(request.ScanRoot.FullName, Is.EqualTo(Path.GetFullPath("src")));
        Assert.That(request.ScanScope, Is.EqualTo(expectedScope));
    }

    [Test]
    public void DefinitionScansTheCurrentCheckoutAndKeepsTheTargetFile()
    {
        // Arrange
        var sut = new ParseDefinitionUseCase([]);

        // Act
        var result = sut.Execute(["definition", "Store.cs", "1", "7"]);

        // Assert
        Assert.That(result, Is.TypeOf<Result<LookupRequest>.Success>());
        var request = ((Result<LookupRequest>.Success)result).Value;
        Assert.That(request.Path, Is.EqualTo("Store.cs"));
        Assert.That(request.ScanRoot.FullName, Is.EqualTo(Environment.CurrentDirectory));
        Assert.That(request.ScanScope, Is.EqualTo(SourceScope.Checkout));
        Assert.That(request.RequiresBinding, Is.True);
    }
}
