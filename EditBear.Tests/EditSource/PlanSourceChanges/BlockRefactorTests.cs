using NUnit.Framework;

namespace EditBear.Tests.EditSource.PlanSourceChanges;

[TestFixture]
public class BlockRefactorTests
{
    private const string Loop = """
        class Totals
        {
            public static int Score(int[] data)
            {
                var total = 0;
                foreach (var value in data)
                {
                    if (value > 0) total += value;
                }
                return total * 2;
            }
        }
        """;

    private string _directory = string.Empty;
    private string _file = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _directory = Directory.CreateTempSubdirectory("editbear-block-").FullName;
        _file = Path.Combine(_directory, "Totals.cs");
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_directory, recursive: true);
    }

    [TestCase("5-9", "var total = Positive(data);", "int[] data")]
    [TestCase("6-9", "total = Positive(data, total);", "int[] data, int total")]
    [TestCase("5-10", "return Positive(data);", "int[] data")]
    public async Task ExtractLines_InfersParametersAndOneOutput(string lines, string call, string parameters)
    {
        File.WriteAllText(_file, Loop);

        var output = await TestCli.Run(_directory, ["--summary", "edit", "Totals.cs", "--in", "Score",
            "--extract-lines", lines, "Positive", "--apply"], 0);

        Assert.That(output, Does.Contain("extracted Positive from Score. Verified 1 file"));
        var content = File.ReadAllText(_file);
        Assert.That(content, Does.Contain(call).And.Contain($"private static int Positive({parameters})"));
        Assert.That(content, Does.Contain("if (value > 0) total += value;"));
        Assert.That(content.Split("foreach"), Has.Length.EqualTo(2));
    }

    [TestCase("--rename", "missing")]
    [TestCase("--extract-lines", "5-6")]
    public async Task FailedSemanticChange_IdentifiesTheOperationAndPreservesBothFiles(string operation, string selection)
    {
        const string first = "class Item { int Get() => 1; }";
        var path = Path.Combine(_directory, "Item.cs");
        File.WriteAllText(path, first);
        File.WriteAllText(_file, Loop);

        var error = await TestCli.Run(_directory, ["edit", "--check", "Item.cs", "--replace", "1", "2",
            "--next", "Totals.cs", "--replace", "2", "3", "--in", "Score", operation, selection, "Positive", "--apply"], 1);

        Assert.That(error, Does.Contain("Totals.cs").And.Contain("Change 2 " + operation).And.Contain("Score"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(first));
        Assert.That(File.ReadAllText(_file), Is.EqualTo(Loop));
    }

    [TestCase("5-6")]
    [TestCase("1-8")]
    [TestCase("0-2")]
    [TestCase("5-99")]
    [TestCase("9-6")]
    public async Task ExtractLines_RejectsPartialStatementsAndInvalidRanges(string range)
    {
        File.WriteAllText(_file, Loop);

        await TestCli.Run(_directory, ["edit", "Totals.cs", "--in", "Score", "--extract-lines", range, "Positive", "--apply"], 1);

        Assert.That(File.ReadAllText(_file), Is.EqualTo(Loop));
    }

    [TestCase("var left = 1; var right = 2;", "return left + right;")]
    [TestCase("if (value == 3) return 1;", "return 2;")]
    public async Task ExtractLines_RefusesMultipleOutputsOrEscapingControlFlow(string selected, string remaining)
    {
        var source = $"class Totals\n{{\n    int Score(int value)\n    {{\n        {selected}\n        {remaining}\n    }}\n}}";
        File.WriteAllText(_file, source);

        await TestCli.Run(_directory, ["edit", "Totals.cs", "--in", "Score", "--extract-lines", "5-5", "Pick", "--apply"], 1);

        Assert.That(File.ReadAllText(_file), Is.EqualTo(source));
    }

    [Test]
    public async Task Rename_ChangesOnlyBoundLoopLocalAndLambdaCapture()
    {
        const string source = """
            using System;
            class Totals
            {
                int cost = 8;
                int Score(int[] items)
                {
                    foreach (var item in items)
                    {
                        var cost = item + this.cost;
                        Func<int> fetch = () => cost;
                        if (fetch() > 0) return cost;
                    }
                    return 0;
                }
            }
            """;
        File.WriteAllText(_file, source);

        await TestCli.Run(_directory, ["edit", "Totals.cs", "--in", "Score", "--rename", "cost", "price", "--apply"], 0);

        Assert.That(File.ReadAllText(_file), Is.EqualTo(source.Replace("var cost", "var price")
            .Replace("=> cost", "=> price").Replace("return cost", "return price")));
    }

    [TestCase("foreach (var cost in items) { if (cost > 0) return cost; }")]
    [TestCase("foreach (var item in items) { if (item is int cost) return cost; }")]
    public async Task Rename_RecognizesLoopAndPatternDeclarations(string body)
    {
        var source = $"class Totals {{ int Score(int[] items) {{ {body} return 0; }} }}";
        File.WriteAllText(_file, source);

        await TestCli.Run(_directory, ["edit", "Totals.cs", "--in", "Score", "--rename", "cost", "price", "--apply"], 0);

        Assert.That(File.ReadAllText(_file), Is.EqualTo(source.Replace("cost", "price")));
    }

    [Test]
    public async Task ExtractLines_PreservesImplicitCallerInformationByRefusingTheMove()
    {
        const string source = "using System.Runtime.CompilerServices;\nclass Totals\n{\n    string Get([CallerMemberName] string from = null) => from;\n    string Score()\n    {\n        return Get();\n    }\n}";
        File.WriteAllText(_file, source);

        await TestCli.Run(_directory, ["edit", "Totals.cs", "--in", "Score", "--extract-lines", "7-7", "Read", "--apply"], 1);

        Assert.That(File.ReadAllText(_file), Is.EqualTo(source));
    }
}
