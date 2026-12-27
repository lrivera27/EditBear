using EditBear.Editing;
using EditBear.Writing;
using NUnit.Framework;

namespace EditBear.Tests.Editing.CheckEditing.CheckProject;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class SiblingDiagnosticTests
{
    private const string Contract = "public class Api { public static int Read() => 1; }";
    private const string Revised = "public class Api { public static int Load() => 1; }";
    private const string WithCompiler = "using Tree = Microsoft.CodeAnalysis.SyntaxTree; " + Contract;
    private const string Caller = "class Caller { int Value => Api.Read(); }";
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("editbear-sibling-");
    private string Project => Path.Combine(root.FullName, "Library.csproj");
    private string Library => Path.Combine(root.FullName, "Api.cs");

    [SetUp]
    public void SetUp()
    {
        File.WriteAllText(Project, "<Project><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>");
    }

    [TearDown]
    public void TearDown()
    {
        root.Delete(recursive: true);
    }

    [Test]
    public void ReportsTheFirstSiblingErrorByFileAndPosition()
    {
        // Arrange
        var second = Path.Combine(root.FullName, "B.cs");
        var first = Path.Combine(root.FullName, "A.cs");
        File.WriteAllText(second, "class B { int Read() => MissingB; }");
        File.WriteAllText(first, "class A { int Read() => FirstMissing + SecondMissing; }");
        var request = new LoadEditGraphRequest
        {
            Project = new ReadEditProjectResult { Sources = [], Changes = [] },
            Libraries = new ProjectLibraries { Framework = "net10.0", Siblings = [Project] }
        };
        var metadata = new EditCompilation();
        var loadGraph = new LoadEditGraphUseCase(metadata);
        var sut = new CheckEditProjectUseCase();
        var graph = loadGraph.Execute(request);

        // Act
        var result = sut.Execute(graph);

        // Assert
        var failure = result as Result<Unit>.Failure;
        Assert.That(failure?.Error, Does.Contain("A.cs"));
        Assert.That(failure?.Error, Does.Contain("FirstMissing"));
        Assert.That(failure?.Error, Does.Not.Contain("SecondMissing"));
        Assert.That(failure?.Error, Does.Not.Contain("MissingB"));
    }

    [Test]
    public void RechecksAChangedContractWithTheSameLengthAndTimestamp()
    {
        // Arrange
        File.WriteAllText(Library, Contract);
        var timestamp = File.GetLastWriteTimeUtc(Library);
        var request = CallerRequest([], strict: true);
        var metadata = new EditCompilation();
        var loadGraph = new LoadEditGraphUseCase(metadata);
        var sut = new CheckEditProjectUseCase();
        var before = loadGraph.Execute(request);
        var original = sut.Execute(before);
        Assert.That(original, Is.TypeOf<Result<Unit>.Success>());
        File.WriteAllText(Library, Revised);
        File.SetLastWriteTimeUtc(Library, timestamp);
        var graph = loadGraph.Execute(request);

        // Act
        var result = sut.Execute(graph);

        // Assert
        var failure = result as Result<Unit>.Failure;
        Assert.That(failure?.Error, Does.Contain("Caller.cs"));
        Assert.That(failure?.Error, Does.Contain("CS0117"));
    }

    [Test]
    public void ComparesAReusedProposalWithTheCurrentOriginalContract()
    {
        // Arrange
        File.WriteAllText(Library, Revised);
        var initial = CallerRequest([]);
        var metadata = new EditCompilation();
        var loadGraph = new LoadEditGraphUseCase(metadata);
        var sut = new CheckEditProjectUseCase();
        var before = loadGraph.Execute(initial);
        var existing = sut.Execute(before);
        Assert.That(existing, Is.TypeOf<Result<Unit>.Success>());
        File.WriteAllText(Library, Contract);
        var change = new SourceChange { Path = Library, Original = Contract, Text = Revised };
        var request = CallerRequest([change]);
        var graph = loadGraph.Execute(request);

        // Act
        var result = sut.Execute(graph);

        // Assert
        var failure = result as Result<Unit>.Failure;
        Assert.That(failure?.Error, Does.Contain("New compiler error"));
        Assert.That(failure?.Error, Does.Contain("CS0117"));
    }

    [Test]
    public void RechecksAnIdenticalProposalWhenCompilerReferencesChange()
    {
        // Arrange
        File.WriteAllText(Library, WithCompiler);
        var initial = CallerRequest([]);
        var metadata = new EditCompilation();
        var loadGraph = new LoadEditGraphUseCase(metadata);
        var sut = new CheckEditProjectUseCase();
        var before = loadGraph.Execute(initial);
        var existing = sut.Execute(before);
        Assert.That(existing, Is.TypeOf<Result<Unit>.Success>());
        File.WriteAllText(Library, Contract);
        var change = new SourceChange { Path = Library, Original = Contract, Text = WithCompiler };
        var request = CallerRequest([change]);
        var graph = loadGraph.Execute(request);

        // Act
        var result = sut.Execute(graph);

        // Assert
        var failure = result as Result<Unit>.Failure;
        Assert.That(failure?.Error, Does.Contain("Api.cs"));
        Assert.That(failure?.Error, Does.Contain("CS0234"));
    }

    private LoadEditGraphRequest CallerRequest(List<SourceChange> changes, bool strict = false)
    {
        var caller = new SourceChange { Path = "Caller.cs", Original = Caller, Text = Caller };

        return new LoadEditGraphRequest
        {
            Project = new ReadEditProjectResult { Sources = [caller], Changes = changes, Strict = strict },
            Libraries = new ProjectLibraries { Framework = "net10.0", Siblings = [Project] }
        };
    }
}
