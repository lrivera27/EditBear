using EditBear.Refactoring;
using EditBear.Writing;
using NUnit.Framework;

namespace EditBear.Tests.Refactoring.ExtractInterface;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class ExtractInterfaceTests
{
    private const string Original = "namespace Data;\npublic class Store<T>(T item) where T : class\n{\n"
        + "    public T Value { get; private set; } = item;\n"
        + "    public T Read() => Value;\n"
        + "    public static void Reset() { }\n"
        + "    private void Save() { }\n}\n";
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("EditBear-");
    private readonly StringWriter output = new();
    private readonly StringWriter error = new();
    private string Store => Path.Combine(root.FullName, "Data", "Store.cs");
    private string Contract => Path.Combine(root.FullName, "Data", "IStore.cs");

    [SetUp]
    public void SetUp()
    {
        root.CreateSubdirectory("Data");
        File.WriteAllText(Store, Original);
    }

    [TearDown]
    public void TearDown()
    {
        output.Dispose();
        error.Dispose();
        root.Delete(recursive: true);
    }

    [TestCase("IStore.cs")]
    [TestCase("Data/IStore.cs")]
    public void ExtractsThePublicInstanceContractBesideAGenericClass(string destination)
    {
        // Arrange
        var sut = CreateCommand();

        // Act
        var exit = sut.Run(["extract-interface", "Data/Store.cs", destination, "--root", root.FullName, "--apply"]);

        // Assert
        Assert.That(exit, Is.Zero, error.ToString());
        Assert.That(File.ReadAllText(Store), Does.Contain("class Store<T>(T item) : IStore<T> where T : class"));
        Assert.That(File.ReadAllText(Contract), Is.EqualTo(
            "namespace Data;\n\npublic interface IStore<T> where T : class\n{\n    T Value { get; }\n    T Read();\n}\n"));
        Assert.That(output.ToString(), Does.Contain("Verified 2 files"));
    }

    [TestCase("--apply")]
    [TestCase("--preview")]
    public void RejectsAContractThatWouldOverwriteAnExistingFile(string mode)
    {
        // Arrange
        var sut = CreateCommand();
        File.WriteAllText(Contract, "namespace Data; public interface IStore { }");

        // Act
        var exit = sut.Run(["extract-interface", "Data/Store.cs", "IStore.cs", "--root", root.FullName, mode]);

        // Assert
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.StartWith("Destination already exists:"));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(File.ReadAllText(Store), Is.EqualTo(Original));
        Assert.That(File.ReadAllText(Contract), Is.EqualTo("namespace Data; public interface IStore { }"));
    }

    [TestCase("Value.cs", "The interface name conflicts with a class member.")]
    [TestCase("Other/IStore.cs", "Choose one public nonpartial class and a sibling interface.")]
    [TestCase("Data/../Data/IStore.cs", "Choose a class file and sibling interface file.")]
    public void InvalidDestinationsLeaveTheClassUnchanged(string destination, string message)
    {
        // Arrange
        var sut = CreateCommand();

        // Act
        var exit = sut.Run(["extract-interface", "Data/Store.cs", destination, "--root", root.FullName, "--apply"]);

        // Assert
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.StartWith(message));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(File.ReadAllText(Store), Is.EqualTo(Original));
        Assert.That(Directory.EnumerateFiles(root.FullName, "*.cs", SearchOption.AllDirectories), Is.EquivalentTo(new[] { Store }));
    }

    private RefactoringCommand CreateCommand()
    {
        var factory = new RefactoringFactory();
        var writer = new SourceWriter();

        return factory.Create(TextReader.Null, output, error, [], true, writer);
    }
}
