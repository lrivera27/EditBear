using System.Diagnostics;
using System.Text.Json.Nodes;
using NUnit.Framework;

namespace EditBear.Tests.EditSource;

[TestFixture]
public class AspNetReferenceEditTests
{
    private const string Framework = "Microsoft.AspNetCore.App";
    private const string Source = "using Microsoft.AspNetCore.Http; class Item { int Code => StatusCodes.Status200OK; }";
    private const string Project = """
        <Project Sdk="Microsoft.NET.Sdk">
          <PropertyGroup>
            <TargetFramework>net10.0</TargetFramework>
            <RestoreSources>$(MSBuildProjectDirectory)</RestoreSources>
            <NuGetAudit>false</NuGetAudit>
          </PropertyGroup>
          <ItemGroup><FrameworkReference Include="Microsoft.AspNetCore.App" /></ItemGroup>
        </Project>
        """;
    private string _root = string.Empty;
    private string _project = string.Empty;
    private string _source = string.Empty;
    private string _snapshot = string.Empty;
    private string _evaluated = string.Empty;

    [OneTimeSetUp]
    public async Task BuildOfflineFixture()
    {
        _root = Directory.CreateTempSubdirectory("editbear-aspnet-").FullName;
        _project = Path.Combine(_root, "Demo.csproj");
        _source = Path.Combine(_root, "Item.cs");
        _snapshot = Path.Combine(_root, "obj", "EditBear.references.json");
        File.WriteAllText(_project, Project);
        File.WriteAllText(_source, Source);

        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = AppContext.BaseDirectory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            ArgumentList =
            {
                "msbuild", _project, "-restore", "-t:Build", "-getItem:ReferencePath",
                "-getProperty:MSBuildProjectFullPath,TargetPath", "-getResultOutputFile:" + _snapshot,
            },
        };
        using var process = Process.Start(start) ?? throw new InvalidOperationException();
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        Assert.That(process.ExitCode, Is.Zero, await output + await error);
        _evaluated = File.ReadAllText(_snapshot);
    }

    [OneTimeTearDown]
    public void CleanUp()
    {
        Directory.Delete(_root, recursive: true);
    }

    [SetUp]
    public void ResetInputs()
    {
        File.WriteAllText(_project, Project);
        File.WriteAllText(_source, Source);
        WriteSnapshot(_evaluated);
    }

    private void WriteSnapshot(string json)
    {
        File.WriteAllText(_snapshot, json);

        // Keep the simulated capture at least as new as its inputs if the VM clock steps back
        var output = Path.Combine(_root, "bin", "Debug", "net10.0", "Demo.dll");
        var files = new List<string> { _project, output, _snapshot };
        var captured = files.Max(File.GetLastWriteTimeUtc);
        File.SetLastWriteTimeUtc(_snapshot, captured);
    }

    private Task<string> Apply(int exitCode)
    {
        return TestCli.Run(_root, ["edit", "--project-references", "Item.cs", "--replace",
            "Status200OK", "Status201Created", "--apply"], exitCode);
    }

    [Test]
    public async Task Apply_UsesTheInstalledPackWithoutCopyLocalAssemblies()
    {
        var dll = Path.Combine(_root, "bin", "Debug", "net10.0", "Microsoft.AspNetCore.Antiforgery.dll");
        Assert.That(File.Exists(dll), Is.False);
        var result = await Apply(0);
        Assert.That(result, Does.Contain("Verified 1 written file"));
        Assert.That(File.ReadAllText(_source), Is.EqualTo(Source.Replace("Status200OK", "Status201Created")));
    }

    [TestCase("external copy")]
    [TestCase("wrong target")]
    [TestCase("wrong package")]
    [TestCase("undeclared")]
    [TestCase("condition")]
    public async Task Apply_RejectsUntrustedFrameworkInputs(string problem)
    {
        var snapshot = JsonNode.Parse(_evaluated) ?? throw new InvalidOperationException();
        var items = snapshot["Items"]?["ReferencePath"]?.AsArray() ?? throw new InvalidOperationException();
        var reference = items.OfType<JsonObject>().Single(item => (string?)item["Filename"] == "Microsoft.AspNetCore.Antiforgery");
        var path = (string?)reference["FullPath"] ?? throw new InvalidOperationException();
        switch (problem)
        {
            case "external copy":
                var copy = Path.Combine(_root, Path.GetFileName(path));
                File.Copy(path, copy);
                reference["FullPath"] = copy;
                break;
            case "wrong target":
                reference["FullPath"] = path.Replace("net10.0", "net8.0");
                break;
            case "wrong package":
                reference["NuGetPackageId"] = "Other.Ref";
                break;
            case "undeclared":
                File.WriteAllText(_project, Project.Replace(Framework, "Other"));
                break;
            case "condition":
                File.WriteAllText(_project, Project.Replace("<ItemGroup>", "<ItemGroup Condition=\"false\">"));
                break;
        }

        WriteSnapshot(snapshot.ToJsonString());
        var result = await Apply(1);
        Assert.That(result, Does.Contain(Framework).And.Not.Contain("Refresh").And.Not.Contain("Verified"));
        Assert.That(File.ReadAllText(_source), Is.EqualTo(Source));
    }
}
