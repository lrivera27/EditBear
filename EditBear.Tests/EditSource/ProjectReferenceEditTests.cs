using System.Text.Json;
using System.Text.Json.Nodes;
using NUnit.Framework;

namespace EditBear.Tests.EditSource;

[TestFixture]
public class ProjectReferenceEditTests
{
    private const string Source = "using NUnit.Framework; public class Example { }";
    private const string Method = "[Test] public void Check() { Assert.That(1, Is.Positive); }";
    private string _root = string.Empty;
    private string _project = string.Empty;
    private string _target = string.Empty;
    private string _snapshot = string.Empty;
    private string _library = string.Empty;
    private string _source = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory("editbear-refs-").FullName;
        var output = Directory.CreateDirectory(Path.Combine(_root, "bin", "Debug", "net10.0"));
        var obj = Directory.CreateDirectory(Path.Combine(_root, "obj"));
        _source = Path.Combine(_root, "Example.cs");
        _project = Path.Combine(_root, "EditBear.Tests.csproj");
        _target = Path.Combine(output.FullName, "EditBear.Tests.dll");
        _library = Path.Combine(output.FullName, "nunit.framework.dll");
        _snapshot = Path.Combine(obj.FullName, "EditBear.references.json");
        File.WriteAllText(_source, Source);
        File.WriteAllText(_project, "<Project/>");
        File.Copy(typeof(ProjectReferenceEditTests).Assembly.Location, _target);
        File.Copy(typeof(TestAttribute).Assembly.Location, _library);
        WriteSnapshot();
    }

    private void WriteSnapshot(bool duplicate = false)
    {
        var library = typeof(TestAttribute).Assembly;
        var item = new
        {
            Filename = "nunit.framework",
            Extension = ".dll",
            FullPath = library.Location,
            FusionName = library.FullName,
        };
        var snapshot = new
        {
            Properties = new { MSBuildProjectFullPath = _project, TargetPath = _target },
            Items = new { ReferencePath = duplicate ? new[] { item, item } : new[] { item } },
        };
        File.WriteAllText(_snapshot, JsonSerializer.Serialize(snapshot));
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_root, recursive: true);
    }

    [Test]
    public async Task Edit_UsesOnlyListedOutputMetadataAndStillChecksTheMethod()
    {
        var args = new List<string> { "edit", "--project-references", "Example.cs", "--add-method" };
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(_library) ?? _root, "Unused.dll"), "not metadata");
        var preview = await TestCli.Run(_root, [.. args, Method, "--preview"], 0);
        Assert.That(preview, Does.Contain("Would change Example.cs"));
        Assert.That(File.ReadAllText(_source), Is.EqualTo(Source));

        var invalid = Method.Replace("Is.Positive", "Is.Unknown");
        var failure = await TestCli.Run(_root, [.. args, invalid, "--apply"], 1);
        Assert.That(failure, Does.Contain("CS0117"));
        Assert.That(File.ReadAllText(_source), Is.EqualTo(Source));

        var result = await TestCli.Run(_root, [.. args, Method, "--apply"], 0);
        Assert.That(result, Does.Contain("Verified 1 written file"));
        Assert.That(File.ReadAllText(_source), Does.Contain(Method));
    }

    [TestCase("net8.0", "net10.0")]
    [TestCase("net9.0", "net9.0")]
    [TestCase("net8.0", "net8.0")]
    public async Task Edit_RefusesMismatchedTargetsAndHostRuntimeSubstitution(string framework, string folder)
    {
        var output = Directory.CreateDirectory(Path.Combine(_root, "bin", "Debug", folder));
        var target = Path.Combine(output.FullName, "EditBear.Tests.dll");
        if (target != _target)
        {
            File.Copy(_target, target);
            File.Copy(_library, Path.Combine(output.FullName, "nunit.framework.dll"));
        }

        // Even a matching snapshot identity must not make the host's System.Runtime a .NET 8 reference
        var pack = Directory.CreateDirectory(Path.Combine(output.FullName, "refs"));
        var runtime = System.Reflection.Assembly.Load("System.Runtime");
        File.Copy(runtime.Location, Path.Combine(pack.FullName, "System.Runtime.dll"));
        var snapshot = JsonNode.Parse(File.ReadAllText(_snapshot))?.AsObject() ?? throw new InvalidOperationException();
        snapshot["Properties"] = new JsonObject
        {
            ["MSBuildProjectFullPath"] = _project,
            ["TargetPath"] = target,
            ["TargetFramework"] = framework,
        };
        var items = snapshot["Items"]?["ReferencePath"]?.AsArray() ?? throw new InvalidOperationException();
        items.Add(new JsonObject
        {
            ["FullPath"] = Path.Combine(_root, "ref", framework, "System.Runtime.dll"),
            ["Filename"] = "System.Runtime",
            ["Extension"] = ".dll",
            ["FusionName"] = runtime.FullName,
            ["FrameworkReferenceName"] = "Microsoft.NETCore.App",
            ["NuGetPackageId"] = "Microsoft.NETCore.App.Ref",
            ["NuGetPackageVersion"] = "8.0.0",
        });
        File.WriteAllText(_snapshot, snapshot.ToJsonString());

        var result = await TestCli.Run(_root,
            ["edit", "--project-references", "Example.cs", "--add-method", Method, "--apply"], 1);
        Assert.That(result, Does.Contain("Refresh obj/EditBear.references.json"));
        Assert.That(File.ReadAllText(_source), Is.EqualTo(Source));
    }

    [TestCase("missing")]
    [TestCase("malformed")]
    [TestCase("duplicate")]
    [TestCase("wrong project")]
    [TestCase("traversal")]
    [TestCase("missing DLL")]
    [TestCase("wrong assembly")]
    [TestCase("stale")]
    [TestCase("multiple projects")]
    [TestCase("linked output")]
    public async Task Edit_RefusesUnverifiedReferencesBeforeWriting(string problem)
    {
        switch (problem)
        {
            case "missing":
                File.Delete(_snapshot);
                break;
            case "malformed":
                File.WriteAllText(_snapshot, "{");
                break;
            case "duplicate":
                WriteSnapshot(duplicate: true);
                break;
            case "wrong project":
                _project = Path.Combine(_root, "Other.csproj");
                WriteSnapshot();
                break;
            case "traversal":
                _target = Path.Combine(_root, "obj", "..", "bin", "Debug", "net10.0", "EditBear.Tests.dll");
                WriteSnapshot();
                break;
            case "missing DLL":
                File.Delete(_library);
                break;
            case "wrong assembly":
                File.Copy(_target, _library, overwrite: true);
                WriteSnapshot();
                break;
            case "stale":
                File.SetLastWriteTimeUtc(_snapshot, DateTime.UtcNow.AddHours(-1));
                break;
            case "multiple projects":
                File.Copy(_project, Path.Combine(_root, "Other.csproj"));
                break;
            case "linked output":
                if (OperatingSystem.IsWindows())
                {
                    Assert.Ignore("Creating Windows symbolic links may require additional privileges.");
                }

                File.Delete(_library);
                File.CreateSymbolicLink(_library, typeof(TestAttribute).Assembly.Location);
                WriteSnapshot();
                break;
        }

        var result = await TestCli.Run(_root,
            ["edit", "--project-references", "Example.cs", "--add-method", Method, "--apply"], 1);
        Assert.That(result, Does.Not.Contain("Verified").And.Not.Contain("CS0246"));
        Assert.That(File.ReadAllText(_source), Is.EqualTo(Source));
    }
}
