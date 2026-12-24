using EditBear.FileEdits;
using NUnit.Framework;

namespace EditBear.Tests.FileEdits;

[TestFixture]
public class ConcurrentEditTests
{
    [Test]
    public void FileWriter_PreservesAnExistingDestinationAndRemovesTheStagedFile()
    {
        var root = Directory.CreateTempSubdirectory("editbear-create-");
        try
        {
            var path = Path.Combine(root.FullName, "Item.cs");
            File.WriteAllText(path, "class Original {}");
            var contents = "class New {}"u8.ToArray();

            Assert.Throws<IOException>(() => FileWriter.Write(path, contents));
            Assert.That(File.ReadAllText(path), Is.EqualTo("class Original {}"));
            Assert.That(Directory.GetFiles(root.FullName), Is.EqualTo(new[] { path }));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Test]
    public void FileWriter_RejectsAnInterveningSaveOfTheSameLength()
    {
        var root = Directory.CreateTempSubdirectory("editbear-stale-");
        try
        {
            var path = Path.Combine(root.FullName, "Item.cs");
            File.WriteAllText(path, "class A {}");
            var original = File.ReadAllBytes(path);
            File.WriteAllText(path, "class B {}");

            var replaced = FileWriter.TryReplace(path, original, "class C {}"u8.ToArray());

            Assert.That(replaced, Is.False);
            Assert.That(File.ReadAllText(path), Is.EqualTo("class B {}"));
            Assert.That(Directory.GetFiles(root.FullName), Has.Length.EqualTo(1));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [TestCase("--preview")]
    [TestCase("--apply")]
    [Platform("Win")]
    public void Edit_RejectsOverlappingTargetsBeforeOpeningAnySource(string mode)
    {
        var root = Directory.CreateTempSubdirectory("editbear-planning-");
        try
        {
            var first = Path.Combine(root.FullName, "First.cs");
            var shared = Path.Combine(root.FullName, "Shared.cs");
            const string original = "class Pending {}";
            File.WriteAllText(first, original);
            File.WriteAllText(shared, original);

            // A reader of First.cs would block a Windows rename. The other target is already claimed
            using var locks = new SourceEditLocks();
            var busy = new PlannedSourceEdit { SourcePath = shared };
            Assert.That(locks.Acquire([busy]), Is.Empty);
            using (File.Open(first, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                // Keep mutex ownership on this thread until the competing command exits
                var run = TestCli.Run(root.FullName, ["edit", "First.cs", "Shared.cs", "--replace", "Pending", "Next", mode], 1);
                var message = run.GetAwaiter().GetResult();
                Assert.That(message, Does.Contain("Another edit").And.Contain("Shared.cs").And.Not.Contain("First.cs"));
            }

            Assert.That(File.ReadAllText(first), Is.EqualTo(original));
            Assert.That(File.ReadAllText(shared), Is.EqualTo(original));
            Assert.That(root.GetFiles(), Has.Length.EqualTo(2));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task ThreeProcessesInOneFolder_CommitOnlyNonConflictingGroups(bool overlap)
    {
        var root = Directory.CreateTempSubdirectory("editbear-agents-").FullName;
        var agents = new List<string> { "First", "Second", "Third" };
        const string original = "class Pending {}";
        try
        {
            foreach (var agent in agents)
            {
                File.WriteAllText(Path.Combine(root, agent + ".cs"), original);
            }

            if (overlap)
            {
                File.WriteAllText(Path.Combine(root, "Shared.cs"), original);
            }

            var runs = agents.Select(async agent =>
            {
                var arguments = new List<string> { "edit", agent + ".cs" };
                if (overlap)
                {
                    arguments.Add("Shared.cs");
                }

                arguments.AddRange(["--replace", "Pending", agent, "--apply"]);
                using var process = TestCli.Start(root, arguments);
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                await process.WaitForExitAsync(timeout.Token);
                var output = await process.StandardOutput.ReadToEndAsync();
                Assert.That(process.ExitCode, Is.AnyOf(0, 1), await process.StandardError.ReadToEndAsync());
                if (process.ExitCode == 0)
                {
                    Assert.That(output, Does.Contain(overlap ? "Verified 2 written" : "Verified 1 written"));
                    return agent;
                }

                return string.Empty;
            });

            var winners = (await Task.WhenAll(runs)).Where(name => name.Length > 0).ToList();
            Assert.That(winners, Has.Count.EqualTo(overlap ? 1 : 3));
            foreach (var agent in agents)
            {
                var expected = winners.Contains(agent) ? original.Replace("Pending", agent) : original;
                Assert.That(File.ReadAllText(Path.Combine(root, agent + ".cs")), Is.EqualTo(expected));
            }

            if (overlap)
            {
                Assert.That(File.ReadAllText(Path.Combine(root, "Shared.cs")), Is.EqualTo(original.Replace("Pending", winners.Single())));
            }

            Assert.That(Directory.GetFiles(root), Has.Length.EqualTo(overlap ? 4 : 3));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
