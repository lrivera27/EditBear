using EditBear.Discovery.Inspect;
using NUnit.Framework;

namespace EditBear.Tests.Discovery.Inspect;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class InspectOrchestratorTests
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("editbear-inspect-");

    [TearDown]
    public void TearDown()
    {
        root.Delete(recursive: true);
    }

    [Test]
    public void ExcerptKeepsBlankLinesInSourceOrder()
    {
        // Arrange
        var sut = CreateOrchestrator();
        var path = Path.Combine(root.FullName, "Store.cs");
        File.WriteAllText(path, "class Store\n{\n\n    void Load() { }\n}");
        var request = new InspectionRequest { Path = path, Around = "Load" };
        var expected = new InspectionSection
        {
            Kind = InspectionKind.Excerpt,
            FirstLine = 1,
            LastLine = 5,
            Text = $"class Store{Environment.NewLine}{{{Environment.NewLine}{Environment.NewLine}    void Load() {{ }}{Environment.NewLine}}}"
        };

        // Act
        var result = sut.Orchestrate(request);

        // Assert
        Assert.That(result, Is.TypeOf<Result<InspectionResult>.Success>());
        Assert.That(result, Has
            .Property("Value")
            .Property("Sections")
            .EqualTo(new List<InspectionSection> { expected })
            .UsingPropertiesComparer());
    }

    [Test]
    public void FirstFailureHasNoPartialResult()
    {
        // Arrange
        var sut = CreateOrchestrator();
        var path = Path.Combine(root.FullName, "Store.cs");
        File.WriteAllText(path, "class Store { }");
        var request = new InspectionRequest { Path = path, Around = "Missing" };

        // Act
        var result = sut.Orchestrate(request);

        // Assert
        Assert.That(result, Is.TypeOf<Result<InspectionResult>.Failure>());
        Assert.That(result, Has.Property("PartialResult").Null);
        Assert.That(result, Has
            .Property("Error")
            .Contains("No exact match for --around."));
    }

    [Test]
    public void MemberExcerptIgnoresTextInOtherMethods()
    {
        // Arrange
        var sut = CreateOrchestrator();
        var path = Path.Combine(root.FullName, "Store.cs");
        File.WriteAllText(path, "class Store\n{\n    void Load() { }\n    void Save() { Load(); }\n}");
        var request = new InspectionRequest { Path = path, Names = ["Load"], Around = "Save" };

        // Act
        var result = sut.Orchestrate(request);

        // Assert
        Assert.That(result, Has
            .Property("Error")
            .EqualTo("No exact match for --around. Method found L3-3, omit --around."));
        Assert.That(result, Has.Property("PartialResult").Null);
    }

    [TestCase("Store.cs", "class Store { void Load() { } void Load(int count) { } }", "Load(int)", "void Load(int count) { }")]
    [TestCase("Store.vb", "Class Store\n    Sub Load(count As Integer)\n    End Sub\nEnd Class", "load(integer)", "    Sub Load(count As Integer)")]
    public void MemberExcerptResolvesLanguageSpecificSignatures(string file, string source, string selector, string expected)
    {
        // Arrange
        var sut = CreateOrchestrator();
        var path = Path.Combine(root.FullName, file);
        File.WriteAllText(path, source);
        var request = new InspectionRequest { Path = path, Names = [selector], Around = "count" };

        // Act
        var result = sut.Orchestrate(request);

        // Assert
        Assert.That(result, Has
            .Property("Value")
            .Property("Sections")
            .Exactly(1)
            .Property("Text")
            .StartsWith(expected));
    }

    [Test]
    public void FailedMemberBodyTakesPrecedenceOverALaterMissingSelector()
    {
        // Arrange
        var sut = CreateOrchestrator();
        var path = Path.Combine(root.FullName, "Store.cs");
        var padding = new string(' ', 5000);
        File.WriteAllText(path, $"class Store {{ void First() {{ }} void Large() {{ {padding} }} }}");
        var request = new InspectionRequest { Path = path, Names = ["First", "Large", "Missing"] };

        // Act
        var result = sut.Orchestrate(request);

        // Assert
        Assert.That(result, Has
            .Property("Error")
            .EqualTo("Use --around to narrow the selection."));
        Assert.That(result, Has
            .Property("PartialResult")
            .Property("Sections")
            .Exactly(1)
            .Property("Text")
            .EqualTo("void First() { }"));
    }

    private InspectOrchestrator CreateOrchestrator()
    {
        var readSource = new ReadInspectionSourceUseCase();
        var indexSource = new IndexInspectionSourceUseCase();
        var matcher = new InspectionMemberMatcher();
        var readExcerpt = new ReadInspectionExcerptUseCase(matcher);
        var readSections = new ReadInspectionSectionsUseCase(matcher);

        return new InspectOrchestrator(readSource, indexSource, readExcerpt, readSections);
    }
}
