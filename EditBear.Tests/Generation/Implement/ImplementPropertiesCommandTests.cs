using EditBear.Generation;
using NUnit.Framework;

namespace EditBear.Tests.Generation.Implement;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class ImplementPropertiesCommandTests
{
    private const string VisualImplementation = "Namespace Global.[Example]\n    Public Class [Visual]\n        Implements [I]\n\n"
        + "        Public ReadOnly Property [Class] As Integer Implements [I].[Class]\n"
        + "        Public Property [Ok] As Boolean Implements [I].[Ok]\n\n"
        + "        Public Sub New(\n            [class] As Integer,\n            [ok] As Boolean)\n"
        + "            Me.[Class] = [class]\n            Me.[Ok] = [ok]\n        End Sub\n"
        + "    End Class\nEnd Namespace\n";
    private const string SharpImplementation = "namespace Example;\n\npublic class Sharp : I\n{\n"
        + "    public int Class { get; }\n    public bool Ok { get; set; }\n\n"
        + "    public Sharp(\n        int @class,\n        bool ok)\n    {\n"
        + "        this.Class = @class;\n        this.Ok = ok;\n    }\n}\n";

    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("editbear-properties-");
    private readonly StringWriter output = new();
    private readonly StringWriter error = new();
    private readonly GenerationFactory factory = new();

    [TearDown]
    public void TearDown()
    {
        output.Dispose();
        error.Dispose();
        root.Delete(recursive: true);
    }

    [TestCase("Visual.vb", "Sharp.cs")]
    [TestCase("Visual.VB", "Sharp.Cs")]
    public void ReadOnlyPropertyAddsConstructorsToBothOutputsInArgumentOrder(string vbFile, string csFile)
    {
        // Arrange
        var sut = factory.Create(false, [], output, error);
        var contract = Path.Combine(root.FullName, "I.cs");
        var vb = Path.Combine(root.FullName, vbFile);
        var cs = Path.Combine(root.FullName, csFile);
        var source = "namespace Example; public interface I { int Class { get; } bool Ok { get; set; } }";
        File.WriteAllText(contract, source);

        // Act
        var status = sut.Run(["implement", contract, vb, cs, "--apply"]);

        // Assert
        Assert.That(status, Is.Zero);
        Assert.That(error.ToString(), Is.Empty);
        Assert.That(output.ToString(), Does.Match(@"Visual\.(vb|VB)[\s\S]*Sharp\.(cs|Cs)"));
        Assert.That(output.ToString(), Does.Contain("Exact match for 2 files, 4 properties, 4 constructor assignments."));
        Assert.That(File.ReadAllText(contract), Is.EqualTo(source));
        Assert.That(File.ReadAllText(vb), Is.EqualTo(VisualImplementation));
        Assert.That(File.ReadAllText(cs), Is.EqualTo(SharpImplementation));
    }

    [Test]
    public void ExplicitConstructorAssignsWritableProperties()
    {
        // Arrange
        var sut = factory.Create(false, [], output, error);
        var contract = Path.Combine(root.FullName, "I.cs");
        var cs = Path.Combine(root.FullName, "C.cs");
        File.WriteAllText(contract, "namespace Example; public interface I { int Count { get; set; } }");

        // Act
        var status = sut.Run(["implement", contract, cs, "--constructor", "--apply"]);

        // Assert
        Assert.That(status, Is.Zero);
        Assert.That(error.ToString(), Is.Empty);
        Assert.That(File.ReadAllText(cs), Does.Contain("this.Count = count;"));
        Assert.That(output.ToString(), Does.Contain("1 constructor assignments."));
    }

    [Test]
    public void VerifiesWritablePropertiesWithoutAnImplicitConstructor()
    {
        // Arrange
        var sut = factory.Create(false, [], output, error);
        var contract = Path.Combine(root.FullName, "I.cs");
        var cs = Path.Combine(root.FullName, "C.cs");
        File.WriteAllText(contract, "namespace Example; public interface I { int Count { get; set; } }");
        File.WriteAllText(cs, "namespace Example;\n\npublic class C : I\n{\n    public int Count { get; set; }\n}\n");

        // Act
        var status = sut.Run(["implement", contract, cs, "--verify"]);

        // Assert
        Assert.That(status, Is.Zero);
        Assert.That(error.ToString(), Is.Empty);
        Assert.That(output.ToString(), Does.StartWith("Exact match for 1 files, 1 properties, 0 constructor assignments."));
    }

    [TestCase("int Id { get; } int ID { get; }")]
    [TestCase("int Count { get; init; }")]
    [TestCase("int Read();")]
    public void RejectsUnsupportedMembersBeforeCheckingDestinations(string members)
    {
        // Arrange
        var sut = factory.Create(false, [], output, error);
        var contract = Path.Combine(root.FullName, "I.cs");
        File.WriteAllText(contract, $"namespace Example; public interface I {{ {members} }}");

        // Act
        var status = sut.Run(["implement", contract, "--unknown", "--preview"]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.StartWith("Expected unique built-in properties with get or get and set."));
        Assert.That(output.ToString(), Is.Empty);
    }

    [TestCase("Count.cs")]
    [TestCase("I.vb")]
    [TestCase("FIRST.vb")]
    [TestCase("Second.txt")]
    public void InvalidLaterDestinationPreventsEveryWrite(string name)
    {
        // Arrange
        var sut = factory.Create(false, [], output, error);
        var contract = Path.Combine(root.FullName, "I.cs");
        var first = Path.Combine(root.FullName, "First.cs");
        var invalid = Path.Combine(root.FullName, name);
        File.WriteAllText(contract, "namespace Example; public interface I { int Count { get; set; } }");

        // Act
        var status = sut.Run(["implement", contract, first, invalid, "--apply"]);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.StartWith($"Invalid implementation destination: {invalid}"));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(File.Exists(first), Is.False);
    }
}
