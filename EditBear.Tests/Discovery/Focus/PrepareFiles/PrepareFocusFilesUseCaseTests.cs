using EditBear.Discovery;
using NUnit.Framework;

namespace EditBear.Tests.Discovery.Focus.PrepareFiles;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class PrepareFocusFilesUseCaseTests
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("editbear-focus-files-");

    [TearDown]
    public void TearDown()
    {
        root.Delete(recursive: true);
    }

    [Test]
    public void ClassifiesSourcesInDiscoveryOrderWithinTheSearchRoot()
    {
        // Arrange
        var testFileNames = new TestFileNames();
        var sut = new PrepareFocusFilesUseCase(testFileNames);
        var parent = root.CreateSubdirectory("Parent.Tests");
        var checkout = parent.CreateSubdirectory("App");
        var testFolder = checkout.CreateSubdirectory("Store.Tests");
        var nested = new FileInfo(Path.Combine(testFolder.FullName, "Orders.VB"));
        var note = new FileInfo(Path.Combine(checkout.FullName, "Readme.txt"));
        var source = new FileInfo(Path.Combine(checkout.FullName, "App.cs"));
        var test = new FileInfo(Path.Combine(checkout.FullName, "AppTests.cs"));
        var request = new PrepareFocusFilesRequest
        {
            Directory = checkout,
            Files = [nested, note, source, test]
        };
        var expected = new List<FocusFile>
        {
            new() { Path = nested.FullName, IsTest = true },
            new() { Path = source.FullName, IsTest = false },
            new() { Path = test.FullName, IsTest = true }
        };

        // Act
        var result = sut.Execute(request);

        // Assert
        Assert.That(result, Has
            .Property("Value")
            .EqualTo(expected)
            .UsingPropertiesComparer());
    }
}
