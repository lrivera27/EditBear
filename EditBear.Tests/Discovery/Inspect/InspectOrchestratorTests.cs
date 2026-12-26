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
        var readSource = new ReadInspectionSourceUseCase();
        var readSections = new ReadInspectionSectionsUseCase();
        var sut = new InspectOrchestrator(readSource, readSections);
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
        var readSource = new ReadInspectionSourceUseCase();
        var readSections = new ReadInspectionSectionsUseCase();
        var sut = new InspectOrchestrator(readSource, readSections);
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
}
