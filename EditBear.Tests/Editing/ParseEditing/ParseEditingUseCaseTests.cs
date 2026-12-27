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

    [TestCase("--rename", "--in Method --rename oldName newName")]
    [TestCase("--extract-lines", "--in Method --extract-lines 4-8 Helper")]
    [TestCase("--after", "--after Anchor Text")]
    [TestCase("--add-dependency", "--add-dependency IStore")]
    [TestCase("--properties", "--properties 'int Rank' 'string Name'")]
    public void MissingOperandsShowTheRequestedOperation(string option, string example)
    {
        // Arrange
        var path = Path.Combine(folder.FullName, "Item.cs");
        File.WriteAllText(path, "class Item {}");
        var input = new ParseEditingRequest { Arguments = ["edit", path, option, "--preview"] };
        var sut = new ParseEditingUseCase();

        // Act
        var result = sut.Execute(input);

        // Assert
        var failure = result as Result<EditingRequest>.Failure;
        Assert.That(failure?.Error, Does.Contain(example));
        Assert.That(File.ReadAllText(path), Is.EqualTo("class Item {}"));
    }

    [Test]
    public void NullableParameterDoesNotTurnAnExactMethodIntoAWildcard()
    {
        // Arrange
        var path = Path.Combine(folder.FullName, "Item.cs");
        var input = new ParseEditingRequest
        {
            Arguments = ["edit", path, "--in", "Read(int?)", "--rename", "old", "current", "--apply"]
        };
        var sut = new ParseEditingUseCase();

        // Act
        var result = sut.Execute(input);

        // Assert
        Assert.That(result is Result<EditingRequest>.Success
        {
            Value.Groups: [{ Operations: [{ Pattern: false, MethodCounts.Count: 0, Counts.Count: 0 }] }]
        }, Is.True);
    }

    [Test]
    public void AnUnscopedRenameShowsHowToChooseBetweenALocalAndAMember()
    {
        // Arrange
        var path = Path.Combine(folder.FullName, "Item.cs");
        File.WriteAllText(path, "enum Color { Red }");
        var input = new ParseEditingRequest { Arguments = ["edit", path, "--rename", "Red", "Crimson", "--apply"] };
        var sut = new ParseEditingUseCase();

        // Act
        var result = sut.Execute(input);

        // Assert
        var failure = result as Result<EditingRequest>.Failure;
        Assert.That(failure?.Error, Does.Contain("--in Method --rename").And.Contain("rename Color.Red Crimson --preview"));
        Assert.That(File.ReadAllText(path), Is.EqualTo("enum Color { Red }"));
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
