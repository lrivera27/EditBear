using EditBear.Editing;
using EditBear.Writing;
using NUnit.Framework;

namespace EditBear.Tests.Editing.CheckEditing.CheckProject;

public class CheckEditProjectUseCaseTests
{
    private const string Conditions = "#if FEATURE && OTHER\nclass Extra {}\n#endif";
    private const string Flag = "[System.Diagnostics.Conditional(\"FEATURE\")] static void Flag(int x) {}";

    [Test]
    public void ChecksConditionalCallsEvenWhenNoDirectiveChangesBranch()
    {
        // Arrange
        var caller = new SourceChange
        {
            Path = "Caller.cs",
            Original = $"class Caller {{ {Flag} void Run() {{ int x = 0; Flag(x); }} }}",
            Text = $"class Caller {{ {Flag} void Run() {{ int x; Flag(x); }} }}"
        };
        var request = WithConditions(caller);
        var metadata = new EditCompilation();
        var loadGraph = new LoadEditGraphUseCase(metadata);
        var sut = new CheckEditProjectUseCase();
        var graph = loadGraph.Execute(request);

        // Act
        var result = sut.Execute(graph);

        // Assert
        var failure = result as Result<Unit>.Failure;
        Assert.That(failure?.Error, Does.Contain("with FEATURE defined"));
        Assert.That(failure?.Error, Does.Contain("Caller.cs"));
        Assert.That(failure?.Error, Does.Contain("CS0165"));
    }

    [Test]
    public void ComparesExistingErrorsUnderTheSameSymbolsAsTheEdit()
    {
        // Arrange
        var caller = new SourceChange
        {
            Path = "Caller.cs",
            Original = $"class Caller {{ {Flag} int Run() {{ int x; Flag(x); return 1; }} }}",
            Text = $"class Caller {{ {Flag} int Run() {{ int x; Flag(x); return 2; }} }}"
        };
        var request = WithConditions(caller);
        var metadata = new EditCompilation();
        var loadGraph = new LoadEditGraphUseCase(metadata);
        var sut = new CheckEditProjectUseCase();
        var graph = loadGraph.Execute(request);

        // Act
        var result = sut.Execute(graph);

        // Assert
        Assert.That(result, Is.TypeOf<Result<Unit>.Success>());
    }

    [TestCase(0)]
    [TestCase(50_000)]
    public void ReportsTheFirstSyntaxErrorInProjectOrder(int paddingLength)
    {
        // Arrange
        var padding = new string(' ', paddingLength);
        var first = new SourceChange { Path = "Z.cs", Text = padding + "class First { void M() { int x = ; } }" };
        var second = new SourceChange { Path = "A.cs", Text = "class Second {" };
        var request = new LoadEditGraphRequest
        {
            Project = new ReadEditProjectResult { Sources = [first, second], Changes = [first, second] },
            Libraries = new ProjectLibraries()
        };
        var metadata = new EditCompilation();
        var loadGraph = new LoadEditGraphUseCase(metadata);
        var sut = new CheckEditProjectUseCase();
        var graph = loadGraph.Execute(request);

        // Act
        var result = sut.Execute(graph);

        // Assert
        var failure = result as Result<Unit>.Failure;
        Assert.That(failure?.Error, Does.Contain("syntax error Z.cs"));
        Assert.That(failure?.Error, Does.Not.Contain("A.cs"));
    }

    private LoadEditGraphRequest WithConditions(SourceChange caller)
    {
        var conditions = new SourceChange { Path = "Extra.cs", Original = Conditions, Text = Conditions };

        return new LoadEditGraphRequest
        {
            Project = new ReadEditProjectResult { Sources = [conditions, caller], Changes = [caller] },
            Libraries = new ProjectLibraries()
        };
    }
}
