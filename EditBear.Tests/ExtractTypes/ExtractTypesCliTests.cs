using NUnit.Framework;

namespace EditBear.Tests.ExtractTypes;

[TestFixture]
public class ExtractTypesCliTests
{
    private string _directory = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _directory = Directory.CreateTempSubdirectory("editbear-types-").FullName;
        Directory.CreateDirectory(Path.Combine(_directory, "Orders"));
        Directory.CreateDirectory(Path.Combine(_directory, "Billing Files"));
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_directory, recursive: true);
    }

    [TestCase("--preview", false)]
    [TestCase("--apply", true)]
    public async Task ExtractTypesCommand_PreservesCodeAndOnlyWritesInApplyMode(string mode, bool writes)
    {
        const string header = "global using System;\nusing Text = System.String;\n[assembly: CLSCompliant(true)]\nnamespace Sample;\nusing Count = System.Int32;\n\n";
        const string movedClass = "/// <summary>A sample type.</summary>\n[Obsolete]\npublic class Moved<T> where T : class\n{\n    public Text Display(Count n) => $$\"\"\"{ {{n}} }\"\"\";\n}\n";
        const string movedRecord = "public sealed record Value(Count Number); // Keep this comment\n";
        const string remaining = "public class Remains { public class Nested { } }\n";
        var source = header + movedClass + "\n" + remaining + "\n" + movedRecord;
        var sourcePath = Path.Combine(_directory, "Orders", "Bundle.cs");
        var classPath = Path.Combine(_directory, "Orders", "Moved.cs");
        var recordPath = Path.Combine(_directory, "Orders", "Value.cs");
        var encoding = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
        File.WriteAllText(sourcePath, source.ReplaceLineEndings("\r\n"), encoding);

        var output = await TestCli.Run(_directory, ["extract-types", Path.Combine("Orders", "Bundle.cs"), "Moved", "Value", mode], 0);

        var label = writes ? "Changed" : "Would change";
        var expected = new List<string>
        {
            $"{label} {Path.Combine("Orders", "Bundle.cs")}",
            $"{label} {Path.Combine("Orders", "Moved.cs")}",
            $"{label} {Path.Combine("Orders", "Value.cs")}",
        };
        if (writes)
        {
            expected.Add("Verified 3 written files against the plan.");
        }

        Assert.That(output.ReplaceLineEndings("\n").TrimEnd('\n').Split('\n'), Is.EqualTo(expected));
        if (!writes)
        {
            Assert.That(File.ReadAllText(sourcePath), Is.EqualTo(source.ReplaceLineEndings("\r\n")));
            Assert.That(File.Exists(classPath), Is.False);
            Assert.That(File.Exists(recordPath), Is.False);
            return;
        }

        const string copiedHeader = "using Text = System.String;\nnamespace Sample;\nusing Count = System.Int32;\n\n";
        Assert.That(File.ReadAllText(classPath), Is.EqualTo((copiedHeader + movedClass).ReplaceLineEndings("\r\n")));
        Assert.That(File.ReadAllText(recordPath), Is.EqualTo((copiedHeader + movedRecord).ReplaceLineEndings("\r\n")));
        Assert.That(File.ReadAllText(sourcePath), Is.EqualTo((header + remaining).ReplaceLineEndings("\r\n")));
        Assert.That(File.ReadAllBytes(classPath).AsSpan().StartsWith(encoding.Preamble), Is.True);
    }

    [TestCase("--preview", false)]
    [TestCase("--apply", true)]
    public async Task ExtractTypes_WithMultipleSources_ReportsChangesInArgumentOrder(string mode, bool writes)
    {
        var first = Path.Combine("Orders", "One.cs");
        var second = Path.Combine("Billing Files", "Two.cs");
        var third = Path.Combine("Orders", "Three.cs");
        const string header = "namespace Sample;\n";
        const string firstSource = header + "\npublic class A { }\n\npublic record B();\n";
        const string secondSource = header + "\npublic record C();\n";
        const string thirdSource = header + "\npublic class D { }\n";
        File.WriteAllText(Path.Combine(_directory, first), firstSource);
        File.WriteAllText(Path.Combine(_directory, second), secondSource);
        File.WriteAllText(Path.Combine(_directory, third), thirdSource);

        var output = await TestCli.Run(_directory, ["extract-types", first, "A", "B", second, "C", third, "D", mode], 0);

        var label = writes ? "Changed" : "Would change";
        var paths = new List<string>
        {
            first, Path.Combine("Orders", "A.cs"), Path.Combine("Orders", "B.cs"),
            second, Path.Combine("Billing Files", "C.cs"),
            third, Path.Combine("Orders", "D.cs"),
        };
        var expected = paths.Select(path => $"{label} {path}").ToList();
        if (writes)
        {
            expected.Add("Verified 7 written files against the plan.");
        }

        Assert.That(output.TrimEnd().ReplaceLineEndings("\n").Split('\n'), Is.EqualTo(expected));
        Assert.That(File.ReadAllText(Path.Combine(_directory, first)), Is.EqualTo(writes ? header : firstSource));
        Assert.That(File.ReadAllText(Path.Combine(_directory, second)), Is.EqualTo(writes ? header : secondSource));
        Assert.That(File.ReadAllText(Path.Combine(_directory, third)), Is.EqualTo(writes ? header : thirdSource));
        foreach (var path in paths)
        {
            var isSource = path == first || path == second || path == third;
            Assert.That(File.Exists(Path.Combine(_directory, path)), Is.EqualTo(isSource || writes), path);
        }
    }

    [TestCase("Missing", "Missing")]
    [TestCase("Moved", "affected by multiple steps")]
    [TestCase("", "at least one type")]
    public async Task ExtractTypes_WithInvalidLaterSource_RejectsEveryWrite(string name, string diagnostic)
    {
        const string source = "namespace Sample;\n\npublic class Moved { }\n";
        var first = Path.Combine(_directory, "First.cs");
        var second = Path.Combine(_directory, "Second.cs");
        File.WriteAllText(first, source);
        File.WriteAllText(second, source);
        var arguments = new List<string> { "extract-types", first, "Moved", second };
        if (name.Length > 0)
        {
            arguments.Add(name);
        }

        arguments.Add("--apply");
        var output = await TestCli.Run(_directory, arguments, 1);

        Assert.That(output, Does.Contain(diagnostic));
        Assert.That(File.ReadAllText(first), Is.EqualTo(source));
        Assert.That(File.ReadAllText(second), Is.EqualTo(source));
        Assert.That(File.Exists(Path.Combine(_directory, "Moved.cs")), Is.False);
    }

    [TestCase("--preview", false)]
    [TestCase("--apply", true)]
    public async Task ExtractTypes_All_KeepsMatchingAndUnrelatedDeclarations(string mode, bool writes)
    {
        const string header = "namespace Sample;\n";
        const string kept = header + "\npublic class Host { public class Nested { } }\n\npublic enum Status { New }\n";
        const string moved = "\npublic record struct Value(int Number);\n";
        const string other = header + "\npublic class Other { }\n";
        var host = Path.Combine(_directory, "Host.cs");
        var bundle = Path.Combine(_directory, "Bundle.cs");
        File.WriteAllText(host, kept + moved);
        File.WriteAllText(bundle, other);

        var output = await TestCli.Run(_directory, ["extract-types", "--all", host, bundle, mode], 0);

        Assert.That(output, Does.Contain("Value.cs").And.Contain("Other.cs"));
        Assert.That(File.ReadAllText(host), Is.EqualTo(writes ? kept : kept + moved));
        Assert.That(File.ReadAllText(bundle), Is.EqualTo(writes ? header : other));
        if (writes)
        {
            Assert.That(File.ReadAllText(Path.Combine(_directory, "Value.cs")), Is.EqualTo(header + moved));
            Assert.That(File.ReadAllText(Path.Combine(_directory, "Other.cs")), Is.EqualTo(other));
            return;
        }

        Assert.That(File.Exists(Path.Combine(_directory, "Value.cs")), Is.False);
        Assert.That(File.Exists(Path.Combine(_directory, "Other.cs")), Is.False);
    }

    [TestCase("class CON { }", "supported type file name")]
    [TestCase("class Item { } class ITEM { }", "duplicate destination")]
    [TestCase("partial class Item { }", "partial")]
    [TestCase("class Host { }", "No top-level")]
    public async Task ExtractTypes_All_ValidatesDiscoveredNamesBeforeWriting(string declaration, string diagnostic)
    {
        var source = $"namespace Sample;\n\n{declaration}\n";
        var path = Path.Combine(_directory, "Host.cs");
        File.WriteAllText(path, source);

        var output = await TestCli.Run(_directory, ["extract-types", "--all", path, "--apply"], 1);

        Assert.That(output, Does.Contain(diagnostic));
        Assert.That(File.ReadAllText(path), Is.EqualTo(source));
        Assert.That(Directory.GetFiles(_directory), Is.EquivalentTo(new List<string> { path }));
    }

    [TestCase("public partial class Moved { }", "partial")]
    [TestCase("public class Host { public class Moved { } }", "top-level")]
    [TestCase("public class Moved { } public class Moved<T> { }", "ambiguous")]
    [TestCase("public struct Moved { } public class Moved<T> { }", "ambiguous")]
    [TestCase("public class Moved { unclosed", "syntax")]
    [TestCase("file class Helper { } public class Moved { }", "file-local")]
    [TestCase("#nullable enable\npublic class Moved { }", "preprocessor")]
    public async Task ExtractTypes_UnsupportedLaterSourceBlocksAllWrites(string declaration, string diagnostic)
    {
        var first = Path.Combine(_directory, "Orders", "First.cs");
        var second = Path.Combine(_directory, "Billing Files", "Bundle.cs");
        const string firstSource = "namespace Sample;\n\npublic class Item { }\n";
        var source = "namespace Sample;\n\n" + declaration + "\n";
        File.WriteAllText(first, firstSource);
        File.WriteAllText(second, source);

        var output = await TestCli.Run(_directory, ["extract-types", first, "Item", second, "Moved", "--apply"], 1);

        Assert.That(output, Does.Contain(diagnostic).IgnoreCase);
        Assert.That(File.ReadAllText(first), Is.EqualTo(firstSource));
        Assert.That(File.ReadAllText(second), Is.EqualTo(source));
        Assert.That(File.Exists(Path.Combine(_directory, "Orders", "Item.cs")), Is.False);
        Assert.That(File.Exists(Path.Combine(_directory, "Billing Files", "Moved.cs")), Is.False);
    }

    [Test]
    public async Task ExtractTypesCommand_WithLongFileNames_MovesTheTypeAndCleansUp()
    {
        var sourceName = new string('A', 243) + ".cs";
        var typeName = new string('B', 243);
        var sourcePath = Path.Combine(_directory, "Orders", sourceName);
        var outputPath = Path.Combine(_directory, "Orders", typeName + ".cs");
        var source = $"namespace Sample;\n\npublic class {typeName} {{ }}\n";
        File.WriteAllText(sourcePath, source);

        await TestCli.Run(_directory, ["extract-types", Path.Combine("Orders", sourceName), typeName, "--apply"], 0);

        Assert.That(File.ReadAllText(sourcePath), Is.EqualTo("namespace Sample;\n"));
        Assert.That(File.ReadAllText(outputPath), Is.EqualTo(source));
        Assert.That(Directory.EnumerateFiles(Path.Combine(_directory, "Orders"), ".editbear-*"), Is.Empty);
    }
}
