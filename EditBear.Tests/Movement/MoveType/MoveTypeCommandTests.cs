using EditBear.Movement;
using NUnit.Framework;

namespace EditBear.Tests.Movement.MoveType;

[NonParallelizable]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class MoveTypeCommandTests
{
    private const string Project = "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>";
    private const string ConsumerProject = "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>"
        + "<ItemGroup><ProjectReference Include=\"../A/A.csproj\"/></ItemGroup></Project>";

    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("editbear-move-");
    private readonly MovementFactory factory = new();
    private readonly StringWriter output = new();
    private readonly StringWriter error = new();
    private readonly string previousDirectory = Environment.CurrentDirectory;

    [SetUp]
    public void SetUp()
    {
        Environment.CurrentDirectory = folder.FullName;
        Directory.CreateDirectory("A");
        Directory.CreateDirectory("B");
        File.WriteAllText("A/A.csproj", Project);
        File.WriteAllText("B/B.csproj", Project);
    }

    [TearDown]
    public void TearDown()
    {
        Environment.CurrentDirectory = previousDirectory;
        output.Dispose();
        error.Dispose();
        folder.Delete(recursive: true);
    }

    [Test]
    public void MovesClassAndRedirectsConsumerReference()
    {
        // Arrange
        var sut = factory.Create(true, [], output, error);
        File.WriteAllText("A/A.cs", "namespace Found;\npublic class A {}\n");
        Directory.CreateDirectory("C");
        File.WriteAllText("C/C.cs", "using Found;\npublic class C { public A Get() => new A(); }");
        File.WriteAllText("C/C.csproj", ConsumerProject);

        // Act
        var status = sut.Run(["move-type", "A/A.cs", "B/New/A.cs", "--namespace", "Other", "--projects",
            "A/A.csproj", "B/B.csproj", "C/C.csproj", "--apply"]);

        // Assert
        Assert.That(status, Is.Zero, error.ToString());
        Assert.That(File.Exists("A/A.cs"), Is.False);
        Assert.That(File.ReadAllText("B/New/A.cs"), Is.EqualTo("namespace Other;\npublic class A {}\n"));
        Assert.That(File.ReadAllText("C/C.cs"), Does.StartWith("using Other;\n"));
        Assert.That(File.ReadAllText("C/C.csproj"), Does.Contain("B.csproj").And.Not.Contain("A.csproj"));
        Assert.That(output.ToString(), Does.Contain("moved 1 class. Verified 4 files"));
    }

    [TestCase("--preview")]
    [TestCase("--apply")]
    public void RejectsCycleCreatedByTheMove(string mode)
    {
        // Arrange
        var sut = factory.Create(false, [], output, error);
        var source = "namespace Found; public class A { public Keep K { get; } }";
        var dependent = "namespace Found; public class Keep { public A M() => new A(); }";
        File.WriteAllText("A/A.cs", source);
        File.WriteAllText("A/K.cs", dependent);

        // Act
        var status = sut.Run(["move-type", "A/A.cs", "B/New/A.cs", "--namespace", "Other", "--projects",
            "A/A.csproj", "B/B.csproj", mode]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.StartWith("Detected project reference cycle."));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(File.ReadAllText("A/A.cs"), Is.EqualTo(source));
        Assert.That(File.ReadAllText("A/K.cs"), Is.EqualTo(dependent));
        Assert.That(File.ReadAllText("A/A.csproj"), Is.EqualTo(Project));
        Assert.That(File.ReadAllText("B/B.csproj"), Is.EqualTo(Project));
        Assert.That(Directory.Exists("B/New"), Is.False);
    }
}
