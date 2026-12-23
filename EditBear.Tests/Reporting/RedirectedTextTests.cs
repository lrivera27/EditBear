using NUnit.Framework;

namespace EditBear.Tests.Reporting;

[TestFixture]
public class RedirectedTextTests
{
    private string _root = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory("editbear-text-").FullName;
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_root, recursive: true);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Focus_RoundTripsSourceTextAndErrorPathsAcrossBothPipes(bool summary)
    {
        const string literal = "Olá 元気 🐻";
        File.WriteAllText(Path.Combine(_root, "Tienda.cs"), $"class Store {{ string Title() => \"{literal}\"; }}");
        File.WriteAllBytes(Path.Combine(_root, "壊れた.cs"), [0xFF, 0xFE, 0x41]);
        var arguments = new List<string> { "focus", "Title" };
        if (summary)
        {
            arguments.Insert(0, "--summary");
        }

        var output = await TestCli.Run(_root, arguments, 0);

        Assert.That(output, Does.Contain(literal).And.Contain("壊れた.cs"));
    }

    [Test]
    public async Task Focus_UsesTheIdentifierFromTheInputStream()
    {
        File.WriteAllText(Path.Combine(_root, "Shop.cs"), "class Shop { int 注文数() => 3; }");

        var output = await TestCli.Run(_root, ["focus", "--task"], 0, "注文数()");

        Assert.That(output, Does.Contain("注文数() => 3;"));
    }

    [Test]
    public async Task BuildSummary_PreservesUnicodeFromRedirectedInput()
    {
        const string warning = "倉庫/Café.cs(7,5): warning CS1030: Kühl 🐻";
        var log = warning + "\nBuild succeeded.\n0 Error(s)\ndotnet build exit code 0";

        var output = await TestCli.Run(_root, ["diagnostics", "--build"], 0, log);

        Assert.That(output.TrimEnd(), Is.EqualTo(warning + Environment.NewLine + "Build succeeded."));
    }
}
