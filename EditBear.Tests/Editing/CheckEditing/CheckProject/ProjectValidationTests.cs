using EditBear.Editing;
using EditBear.Writing;
using NUnit.Framework;

namespace EditBear.Tests.Editing.CheckEditing.CheckProject;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class ProjectValidationTests
{
    private const string ProjectFile = "<Project><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>";
    private const string Caller = "class Caller { int Value => Api.Read(); }";
    private const string Library = """
        public static class Api
        {
        #if FEATURE
            public static int Read() => 1;
        #else
            public static int Load() => 2;
        #endif
        }
        """;

    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("editbear-validation-");

    [TearDown]
    public void TearDown()
    {
        root.Delete(recursive: true);
    }

    [Test]
    public void ChecksConditionalCallsInPlainLibraryFilesForSymbolsInTheCaller()
    {
        // Arrange
        var project = Path.Combine(root.FullName, "Library.csproj");
        var source = Path.Combine(root.FullName, "Library.cs");
        File.WriteAllText(project, ProjectFile);
        File.WriteAllText(source, """
            public class Api
            {
                [System.Diagnostics.Conditional("FEATURE")]
                static void Trace(int value) { }

                public static void Run() { int value; Trace(value); }
            }
            """);
        var text = "#if FEATURE\nclass Feature {}\n#endif";
        var caller = new SourceChange { Path = "Caller.cs", Original = text, Text = text };
        var request = LibraryRequest(project, caller, []);
        var metadata = new EditCompilation();
        var loadGraph = new LoadEditGraphUseCase(metadata);
        var graph = loadGraph.Execute(request);
        var sut = new CheckEditProjectUseCase();

        // Act
        var result = sut.Execute(graph);

        // Assert
        var failure = result as Result<Unit>.Failure;
        Assert.That(failure?.Error, Does.Contain("with FEATURE defined").And.Contain("Library.cs").And.Contain("CS0165"));
    }

    [Test]
    public void StartsTheNextCallerWithDefaultSymbolsAfterAConditionalLibraryCheck()
    {
        // Arrange
        var project = Path.Combine(root.FullName, "Library.csproj");
        var source = Path.Combine(root.FullName, "Api.cs");
        File.WriteAllText(project, ProjectFile);
        File.WriteAllText(source, Library);
        var first = new SourceChange { Path = "First.cs", Original = "class First {}", Text = "class First {}" };
        var initial = LibraryRequest(project, first, [], strict: true);
        var metadata = new EditCompilation();
        var loadGraph = new LoadEditGraphUseCase(metadata);
        var graph = loadGraph.Execute(initial);
        var sut = new CheckEditProjectUseCase();
        var valid = sut.Execute(graph);
        Assert.That(valid, Is.TypeOf<Result<Unit>.Success>());
        var caller = new SourceChange { Path = "Caller.cs", Original = Caller, Text = Caller };
        var request = LibraryRequest(project, caller, [], strict: true);
        var next = loadGraph.Execute(request);

        // Act
        var result = sut.Execute(next);

        // Assert
        var failure = result as Result<Unit>.Failure;
        Assert.That(failure?.Error, Does.Contain("Caller.cs").And.Contain("CS0117"));
        Assert.That(failure?.Error, Does.Not.Contain("with FEATURE defined"));
    }

    [Test]
    public void ComparesTheOriginalLibraryUnderTheFailingConfiguration()
    {
        // Arrange
        var project = Path.Combine(root.FullName, "Library.csproj");
        var source = Path.Combine(root.FullName, "Api.cs");
        File.WriteAllText(project, ProjectFile);
        File.WriteAllText(source, Library);
        // The call already fails by default and breaks for the first time with FEATURE defined
        var updated = Library.Replace("Read() => 1", "Load() => 1");
        var change = new SourceChange { Path = source, Original = Library, Text = updated };
        var caller = new SourceChange { Path = "Caller.cs", Original = Caller, Text = Caller };
        var request = LibraryRequest(project, caller, [change]);
        var metadata = new EditCompilation();
        var loadGraph = new LoadEditGraphUseCase(metadata);
        var graph = loadGraph.Execute(request);
        var sut = new CheckEditProjectUseCase();

        // Act
        var result = sut.Execute(graph);

        // Assert
        var failure = result as Result<Unit>.Failure;
        Assert.That(failure?.Error, Does.Contain("with FEATURE defined").And.Contain("Caller.cs").And.Contain("CS0117"));
    }

    private LoadEditGraphRequest LibraryRequest(
        string project,
        SourceChange caller,
        List<SourceChange> changes,
        bool strict = false)
    {
        return new LoadEditGraphRequest
        {
            Project = new ReadEditProjectResult { Sources = [caller], Changes = changes, Strict = strict },
            Libraries = new ProjectLibraries { Framework = "net10.0", Siblings = [project] }
        };
    }
}
