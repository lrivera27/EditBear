using NUnit.Framework;

namespace EditBear.Tests.EditSource.PlanSourceChanges;

[TestFixture]
public class MethodEditSequenceTests
{
    private const string Source = """
        class Sample
        {
            int Get(int rows)
            {
                var size = rows;
                System.Func<int> read = () => size;
                return read() + 25;
            }

            int Other() { var size = 25; return size; }
        }
        """;
    private string _root = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory("editbear-method-steps-").FullName;
        File.WriteAllText(Path.Combine(_root, "Shop.csproj"), "<Project />");
        Write("A", Source);
        Write("B", Source);
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_root, recursive: true);
    }

    [TestCase("--preview")]
    [TestCase("--apply")]
    public async Task MixedSteps_UsePriorTextAndBindingsInEachFile(string mode)
    {
        var output = await TestCli.Run(_root, ["--summary", "edit",
            "A.cs", "--in=1", "Get*", "--replace", "25", "30", "--rename", "size", "limit",
            "--replace", "=> limit;", "=> limit + 2;", "--rename", "limit", "capacity",
            "--next", "B.cs", "--in", "Get", "--rename", "size", "limit", "--replace", "25", "32", mode], 0);

        if (mode == "--preview")
        {
            Assert.That(output, Does.Contain("Would change A.cs").And.Contain("Would change B.cs").And.Not.Contain("Verified"));
            Check("A", Source);
            Check("B", Source);
            return;
        }

        Assert.That(output, Does.Contain("Verified 2 files"));
        Check("A", Source.Replace("size = rows", "capacity = rows").Replace("=> size;", "=> capacity + 2;")
            .Replace("read() + 25", "read() + 30"));
        Check("B", Source.Replace("size = rows", "limit = rows").Replace("=> size;", "=> limit;")
            .Replace("read() + 25", "read() + 32"));
    }

    [TestCase("--before", "return read()")]
    [TestCase("--after", "() => size;")]
    public async Task InsertedStatements_AreBoundBeforeTheRename(string option, string anchor)
    {
        var output = await TestCli.Run(_root, ["--summary", "edit", "A.cs", "B.cs", "--in", "Get",
            option, anchor, "size += 2;", "--rename", "size", "limit", "--apply"], 0);

        Assert.That(output, Does.Contain("Verified 2 files"));
        var expected = Source.Replace("size = rows", "limit = rows").Replace("=> size;", "=> limit;")
            .Replace("return read()", $"limit += 2;{Environment.NewLine}        return read()");
        Check("A", expected);
        Check("B", expected);
    }

    [Test]
    public async Task LaterRefactor_SeesTheCompletedStepsAndWritesOnce()
    {
        var output = await TestCli.Run(_root, ["--summary", "refactor", "edit", "A.cs", "B.cs",
            "--in", "Get", "--rename", "size", "limit", "--between", "() => ", ";\n        return", "limit + 1",
            "--then", "edit", "B.cs", "--in", "Get", "--rename", "limit", "quantity", "--apply"], 0);

        Assert.That(output, Does.Contain("Verified 2 files"));
        var expected = Source.Replace("size = rows", "limit = rows").Replace("=> size;", "=> limit + 1;");
        Check("A", expected);
        Check("B", expected.Replace("limit", "quantity"));
    }

    [TestCase("A.cs", "B.cs", 2, "no exact match")]
    [TestCase("B.cs", "A.cs", 1, "unambiguous local")]
    public async Task Failure_UsesFileOrderBeforeStepOrder(string first, string second, int step, string reason)
    {
        var noMatch = Source.Replace("read() + 25", "read() + 20");
        var noLocal = Source.Replace("size", "amount");
        Write("A", noMatch);
        Write("B", noLocal);

        var error = await TestCli.Run(_root, ["--summary", "edit", first, second, "--in", "Get",
            "--rename", "size", "limit", "--replace", "25", "30", "--apply"], 1);

        Assert.That(error, Does.Contain(first).And.Contain($"Change {step}").And.Contain(reason)
            .And.Not.Contain(second).And.Not.Contain("Verified"));
        Check("A", noMatch);
        Check("B", noLocal);
    }

    [TestCase(true, "compiler errors")]
    [TestCase(false, "CS0103")]
    public async Task CompilerError_BlocksAllWritesAtEitherStep(bool replaceFirst, string reason)
    {
        var replace = new List<string> { "--replace", "25", "missing" };
        var rename = new List<string> { "--rename", "size", "limit" };
        var first = replaceFirst ? replace : rename;
        var second = replaceFirst ? rename : replace;

        var error = await TestCli.Run(_root, ["--summary", "edit", "A.cs", "B.cs", "--in", "Get",
            .. first, .. second, "--apply"], 1);

        Assert.That(error, Does.Contain("A.cs").And.Contain(reason).And.Not.Contain("Verified"));
        Check("A", Source);
        Check("B", Source);
    }

    [TestCase("A.cs", "B.cs", true)]
    [TestCase("B.cs", "A.cs", false)]
    public async Task FileLevelChanges_ExposeDeclarationsInRequestOrder(string first, string second, bool succeeds)
    {
        const string provider = "class Sample { public static int Old() => 25; int Get() { var size = 1; return size; } }";
        const string client = "class Sample { int Old() => 25; int Get() { var size = A.Next(); return size; } }";
        Write("A", provider);
        Write("B", client);

        var output = await TestCli.Run(_root, ["--summary", "edit", first, second,
            "--replace", "Old()", "Next()", "--in", "Get", "--rename", "size", "limit", "--apply"], succeeds ? 0 : 1);

        if (succeeds)
        {
            Assert.That(output, Does.Contain("Verified 2 files"));
            Check("A", provider.Replace("Old()", "Next()").Replace("size", "limit"));
            Check("B", client.Replace("Old()", "Next()").Replace("size", "limit"));
            return;
        }

        Assert.That(output, Does.Contain("B.cs").And.Contain("compiler errors").And.Not.Contain("Verified"));
        Check("A", provider);
        Check("B", client);
    }

    private void Write(string name, string text)
    {
        File.WriteAllText(Path.Combine(_root, name + ".cs"), text.Replace("Sample", name).ReplaceLineEndings());
    }

    private void Check(string name, string expected)
    {
        var actual = File.ReadAllText(Path.Combine(_root, name + ".cs"));
        Assert.That(actual, Is.EqualTo(expected.Replace("Sample", name).ReplaceLineEndings()));
    }
}
