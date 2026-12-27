using EditBear.Refactoring;
using EditBear.Writing;
using NUnit.Framework;

namespace EditBear.Tests.Refactoring;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class DependencyForwardingTests
{
    private const string Source = """
        interface IClock { }
        class Session { public IClock Clock { get; } }
        class Job
        {
            /// <param name="id">Identifier</param>
            public Job(int id)
            {
            }
        }
        class Factory
        {
            Job First(Session session) => new Job(id: 1);
        }
        """;
    private const string Revised = """
        interface IClock { }
        class Session { public IClock Clock { get; } }
        class Job
        {
            private readonly IClock _clock;
            /// <param name="clock">Time &amp; &lt;zone&gt;</param>
            /// <param name="id">Identifier</param>
            public Job(IClock clock, int id)
            {
                _clock = clock;
            }
        }
        class Factory
        {
            Job First(Session session) => new Job(clock: session.Clock, id: 1);
        }
        """;
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("EditBear-");
    private readonly StringWriter output = new();
    private readonly StringWriter error = new();
    private string SourcePath => Path.Combine(folder.FullName, "Source.cs");

    [SetUp]
    public void SetUp()
    {
        File.WriteAllText(SourcePath, Source);
    }

    [TearDown]
    public void TearDown()
    {
        output.Dispose();
        error.Dispose();
        folder.Delete(recursive: true);
    }

    [TestCase("inject")]
    [TestCase("add-dependency")]
    public void InsertsTheNamedArgumentAndEscapedDocumentationAtTheSamePosition(string verb)
    {
        // Arrange
        var sut = CreateCommand();
        List<string> arguments = [verb, "Job", "IClock", "--argument", "session.Clock", "--position", "1",
            "--param-doc", "Time & <zone>", "--root", folder.FullName, "--apply"];

        // Act
        var exit = sut.Run(arguments);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(File.ReadAllText(SourcePath), Is.EqualTo(Revised));
        Assert.That(output.ToString(), Does.Contain("added IClock to Job and updated 1 call"));
    }

    [TestCase("int session", "Expected a readable instance property.")]
    [TestCase("Session other", "Expected a parameter, field or local.")]
    public void InvalidSecondCallerLeavesEveryDeclarationAndCallUntouched(string parameter, string reason)
    {
        // Arrange
        var path = Path.Combine(folder.FullName, "ZOther.cs");
        var caller = $"class Other {{ Job Make({parameter}) => new(2); }}";
        File.WriteAllText(path, caller);
        var sut = CreateCommand();
        List<string> arguments = ["inject", "Job", "IClock", "--argument", "session.Clock", "--root", folder.FullName, "--apply"];

        // Act
        var exit = sut.Run(arguments);

        // Assert
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.StartWith(reason));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(File.ReadAllText(SourcePath), Is.EqualTo(Source));
        Assert.That(File.ReadAllText(path), Is.EqualTo(caller));
    }

    private RefactoringCommand CreateCommand()
    {
        var factory = new RefactoringFactory();
        var writer = new SourceWriter();

        return factory.Create(TextReader.Null, output, error, [], true, writer);
    }
}
