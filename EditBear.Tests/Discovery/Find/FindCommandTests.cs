using EditBear.Discovery;
using NUnit.Framework;

namespace EditBear.Tests.Discovery.Find;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class FindCommandTests
{
    private readonly string path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.cs");
    private readonly StringWriter output = new();
    private readonly StringWriter error = new();

    [TearDown]
    public void TearDown()
    {
        output.Dispose();
        error.Dispose();
        File.Delete(path);
    }

    [TestCase("Usage: find", "find")]
    [TestCase("bare name", "find", " ", "Input.cs")]
    [TestCase("Usage: find", "find", "Customer", "Input.cs", "extra")]
    [TestCase("existing directory", "find", "Customer", "Input.txt")]
    public void RejectsInvalidArgumentsBeforeReadingFiles(string expectedError, params string[] arguments)
    {
        // Arrange
        var sut = CreateCommand();
        var request = arguments.ToList();

        // Act
        var exitCode = sut.Run(request);

        // Assert
        Assert.That(exitCode, Is.EqualTo(1));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(error.ToString(), Does.Contain(expectedError));
    }

    [Test]
    public void ReportsUnreadableFileWithoutReportingMatches()
    {
        // Arrange
        var sut = CreateCommand();

        // Act
        var exitCode = sut.Run(["find", "Customer", path]);

        // Assert
        Assert.That(exitCode, Is.EqualTo(1));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(error.ToString(), Does.Contain(path));
    }

    [TestCase("class Customer { }", "Definition {0}:1\nCustomer name candidates: 1\n")]
    [TestCase("class Other { }", "Customer name candidates: 0\n")]
    [TestCase("// class Customer\nclass Customer<T> { }", "Definition {0}:2\nCustomer name candidates: 1\n")]
    [TestCase("class Outer {\n class Customer { } }", "Definition {0}:2\nCustomer name candidates: 1\n")]
    [TestCase("partial class Customer { }\npartial class Customer { }", "Definition {0}:1\n  Definition 2\nCustomer name candidates: 2\n")]
    [TestCase("class customer { } class CustomerOrder { }", "Customer name candidates: 0\n")]
    [TestCase("interface Customer { } // class Customer", "Definition {0}:1\nCustomer name candidates: 1\n")]
    [TestCase("class Store { Customer item; }", "Use {0}:1\nCustomer name candidates: 1\n")]
    [TestCase("class Store {\n void Customer() { }\n void Run() { Customer(); var name = nameof(Customer); }\n}", "Definition {0}:2\n  Call 3 in Run\n  Use 3 in Run\nCustomer name candidates: 3\n")]
    public void ReportsMatchesAndCount(string source, string expectedOutput)
    {
        // Arrange
        var sut = CreateCommand();
        File.WriteAllText(path, source);
        var relative = Path.GetRelativePath(Environment.CurrentDirectory, path);
        var expected = string.Format(expectedOutput, relative);

        // Act
        var exitCode = sut.Run(["find", "Customer", path]);

        // Assert
        Assert.That(exitCode, Is.Zero);
        var lines = output
            .ToString()
            .ReplaceLineEndings("\n");

        Assert.That(lines, Is.EqualTo(expected));
        Assert.That(error.ToString(), Is.Empty);
    }

    private DiscoveryCommand CreateCommand()
    {
        var factory = new DiscoveryCommandFactory();

        return factory.Create(null, output, error);
    }
}
