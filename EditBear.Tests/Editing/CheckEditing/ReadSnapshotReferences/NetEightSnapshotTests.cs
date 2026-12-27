using System.Diagnostics;
using System.Runtime.InteropServices;
using NUnit.Framework;

namespace EditBear.Tests.Editing.CheckEditing.ReadSnapshotReferences;

public class NetEightSnapshotTests
{
    private const string Source = "public class Older { public int Rate => 42; }";
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("editbear-snapshot-");

    [OneTimeSetUp]
    public async Task CaptureBuild()
    {
        var runtime = RuntimeEnvironment.GetRuntimeDirectory();
        var installation = new DirectoryInfo(runtime).Parent?.Parent?.Parent;
        var packs = Path.Combine(installation?.FullName ?? "", "packs", "Microsoft.NETCore.App.Ref");

        if (!Directory.Exists(packs) || Directory.GetDirectories(packs, "8.0.*").Length != 1)
            Assert.Ignore("This fixture requires a local .NET 8 targeting pack.");

        var project = Path.Combine(root.FullName, "Older.csproj");
        var snapshot = Path.Combine(root.FullName, "obj", "EditBear.references.json");
        File.WriteAllText(Path.Combine(root.FullName, "Older.cs"), Source);
        File.WriteAllText(project, """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net8.0</TargetFramework>
                <RestoreSources>$(MSBuildProjectDirectory)</RestoreSources>
                <NuGetAudit>false</NuGetAudit>
              </PropertyGroup>
            </Project>
            """);
        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = AppContext.BaseDirectory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            ArgumentList =
            {
                "msbuild", project, "-restore", "-t:Build", "-p:PreserveCompilationContext=true",
                "-getItem:ReferencePath", "-getProperty:MSBuildProjectFullPath,TargetPath,TargetFramework",
                "-getResultOutputFile:" + snapshot
            }
        };
        using var process = Process.Start(start) ?? throw new AssertionException("Could not run the SDK.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        Assert.That(process.ExitCode, Is.Zero, await output + await error);
    }

    [OneTimeTearDown]
    public void CleanUp()
    {
        root.Delete(recursive: true);
    }

    [TestCase("public int Value() => 1;", 0, "Would change Older.cs")]
    [TestCase("public void NewApi() { _ = new System.Threading.Lock(); }", 1, "CS0234")]
    public async Task UsesTheCopiedFrameworkWithoutMixingInTheHostRuntime(string method, int exitCode, string expected)
    {
        // Arrange
        var source = Path.Combine(root.FullName, "Older.cs");
        List<string> arguments = ["edit", "--project-references", "Older.cs", "--add-method", method, "--preview"];

        // Act
        var result = await TestCli.Run(root.FullName, arguments, exitCode);

        // Assert
        Assert.That(result, Does.Contain(expected));
        Assert.That(File.ReadAllText(source), Is.EqualTo(Source));
    }
}
