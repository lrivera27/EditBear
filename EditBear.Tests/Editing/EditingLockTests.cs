using System.Security.Cryptography;
using System.Text;
using EditBear.Editing;
using NUnit.Framework;

namespace EditBear.Tests.Editing;

[Platform("Win")]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class EditingLockTests
{
    private const string Original = "class Pending {}";
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("EditBear-");
    private readonly StringWriter output = new();
    private readonly StringWriter error = new();

    [TearDown]
    public void TearDown()
    {
        output.Dispose();
        error.Dispose();
        folder.Delete(recursive: true);
    }

    [TestCase("EditBear.FileExtraction.", "--preview")]
    [TestCase("EditBear.FileExtraction.", "--apply")]
    [TestCase("EditBear-", "--preview")]
    [TestCase("EditBear-", "--apply")]
    public void CompetingEditInALaterGroupStopsBeforeAnySourceIsRead(string prefix, string mode)
    {
        // Arrange
        var first = Path.Combine(folder.FullName, "First.cs");
        var shared = Path.Combine(folder.FullName, "Shared.cs");
        File.WriteAllText(first, Original);
        File.WriteAllText(shared, Original);
        var key = Encoding.UTF8.GetBytes(shared.ToUpperInvariant());
        var digest = SHA256.HashData(key);
        var name = prefix + Convert.ToHexString(digest);
        using var gate = new Mutex(true, name);
        using var reader = File.Open(first, FileMode.Open, FileAccess.Read, FileShare.None);
        var factory = new EditingFactory();
        var sut = factory.Create(output, error, [], true);
        List<string> arguments = ["edit", first, "--replace", "Pending", "Next",
            "--next", shared, "--replace", "Pending", "Next", mode];

        // Act
        var status = RunOnAnotherThread(sut, arguments, gate);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.Contain("Another edit").And.Contain("Shared.cs").And.Not.Contain("First.cs"));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(File.ReadAllText(shared), Is.EqualTo(Original));
    }

    [TestCase("EditBear.FileExtraction.", "")]
    [TestCase("EditBear-", "")]
    [TestCase("EditBear-", @"\\?\")]
    public void DevicePathHonorsExistingWindowsEditLocks(string prefix, string device)
    {
        // Arrange
        var path = Path.Combine(folder.FullName, "Shared.cs");
        File.WriteAllText(path, Original);
        var locked = device + path;
        var key = Encoding.UTF8.GetBytes(locked.ToUpperInvariant());
        var digest = SHA256.HashData(key);
        var name = prefix + Convert.ToHexString(digest);
        using var gate = new Mutex(true, name);
        var factory = new EditingFactory();
        var sut = factory.Create(output, error, [], true);
        List<string> arguments = ["edit", @"\\?\" + path, "--replace", "Pending", "Next", "--preview"];

        // Act
        var status = RunOnAnotherThread(sut, arguments, gate);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.Contain("Another edit").And.Contain("Shared.cs"));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(File.ReadAllText(path), Is.EqualTo(Original));
    }

    [TestCase("--preview")]
    [TestCase("--apply")]
    public void DifferentSpellingsOfTheSameTargetCannotSplitABatch(string mode)
    {
        // Arrange
        var path = Path.Combine(folder.FullName, "Shared.cs");
        File.WriteAllText(path, Original);
        var factory = new EditingFactory();
        var sut = factory.Create(output, error, [], true);
        List<string> arguments = ["edit", path, "--replace", "Pending", "First",
            "--next", @"\\?\" + path, "--replace", "Pending", "Second", mode];

        // Act
        var status = sut.Run(arguments);

        // Assert
        Assert.That(status, Is.EqualTo(1));
        Assert.That(error.ToString(), Does.Contain("Duplicate target").And.Contain("Shared.cs"));
        Assert.That(output.ToString(), Is.Empty);
        Assert.That(File.ReadAllText(path), Is.EqualTo(Original));
    }

    private int RunOnAnotherThread(EditingCommand command, List<string> arguments, Mutex gate)
    {
        // A mutex is recursive for its owning thread
        var run = Task.Factory.StartNew(
            () => command.Run(arguments),
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);

        try
        {
            return run
                .GetAwaiter()
                .GetResult();
        }
        finally
        {
            gate.ReleaseMutex();
        }
    }
}
