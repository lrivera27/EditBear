using EditBear.Editing;
using NUnit.Framework;

namespace EditBear.Tests.Editing;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class ParseEditingUseCaseTests
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("EditBear-");

    [TearDown]
    public void TearDown()
    {
        folder.Delete(recursive: true);
    }

    [TestCase("Item.cs", "Item*.cs")]
    [TestCase("*.cs", "./Item.cs")]
    public void ExplicitAndWildcardAliasesAreDuplicatesInsideTheRefactorRoot(string first, string second)
    {
        // Arrange
        var path = Path.Combine(folder.FullName, "Item.cs");
        File.WriteAllText(path, "class Item {}");
        var input = new ParseEditingRequest
        {
            Arguments = ["edit", first, second, "--replace", "Item", "Other", "--preview"],
            Root = folder.FullName
        };
        var sut = new ParseEditingUseCase();

        // Act
        var result = sut.Execute(input);

        // Assert
        Assert.That(result, Is.TypeOf<Result<EditingRequest>.Failure>());
        Assert.That(result, Has
            .Property("Error")
            .Contains("affected by multiple steps in one group."));
    }
}
