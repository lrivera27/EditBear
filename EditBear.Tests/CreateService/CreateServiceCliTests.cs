using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using NUnit.Framework;

namespace EditBear.Tests.CreateService;

[TestFixture]
public class CreateServiceCliTests
{
    private const string Example = "services.AddScoped<Clock>();";
    private const string Program = """
        using Microsoft.Extensions.DependencyInjection;
        using App;
        var services = new ServiceCollection();
            services.AddScoped<Clock>(); // keep
        services.AddSingleton<Logger>();
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var type = System.Type.GetType("App.Services.Report", true);
        var first = scope.ServiceProvider.GetRequiredService(type);
        var second = scope.ServiceProvider.GetRequiredService(type);
        System.Console.WriteLine(first.GetType().FullName + " " + object.ReferenceEquals(first, second));
        """;
    private const string Project = """
        <Project Sdk="Microsoft.NET.Sdk">
          <PropertyGroup><TargetFramework>net10.0</TargetFramework><OutputType>Exe</OutputType></PropertyGroup>
          <ItemGroup><FrameworkReference Include="Microsoft.AspNetCore.App" /></ItemGroup>
        </Project>
        """;
    private string _root = string.Empty;
    private string _program = string.Empty;
    private string _destination = string.Empty;
    private List<string> _arguments = [];

    [SetUp]
    public void SetUp()
    {
        var runtime = new DirectoryInfo(RuntimeEnvironment.GetRuntimeDirectory());
        var shared = runtime.Parent?.Parent ?? throw new DirectoryNotFoundException();
        var framework = Path.Combine(shared.FullName, "Microsoft.AspNetCore.App", runtime.Name);
        if (!Directory.Exists(framework))
        {
            Assert.Ignore("Requires the SDK's matching ASP.NET Core shared framework.");
        }

        _root = Directory.CreateTempSubdirectory("editbear-service-").FullName;
        _program = Path.Combine(_root, "Program.cs");
        _destination = Path.Combine(_root, "New Services", "Report.cs");
        File.WriteAllText(Path.Combine(_root, "App.csproj"), Project);
        File.WriteAllText(Path.Combine(_root, "Types.cs"), "namespace App; public class Clock {} public class Logger {}");
        File.WriteAllText(_program, Program.ReplaceLineEndings("\r\n"), Encoding.Unicode);
        _arguments =
        [
            "--reference", Path.Combine(framework, "Microsoft.Extensions.DependencyInjection.Abstractions.dll"),
            "--reference", Path.Combine(framework, "Microsoft.Extensions.DependencyInjection.dll"),
            "create-service", _destination, "App.Services", "--like", "Program.cs", "App.Clock", "--inject", "App.Clock", "App.Logger",
        ];
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Test]
    public async Task CreateService_PreservesSourceAndResolvesWithinScope()
    {
        var source = File.ReadAllText(_program);
        var preview = await TestCli.Run(_root, [.. _arguments, "--preview"], 0);
        Assert.That(preview, Does.Contain("Would change Program.cs").And.Contain("Report.cs"));
        Assert.That(File.ReadAllText(_program), Is.EqualTo(source));
        Assert.That(Directory.Exists(Path.Combine(_root, "New Services")), Is.False);

        var output = await TestCli.Run(_root, ["--summary", .. _arguments, "--apply"], 0);
        Assert.That(output, Does.Contain("Verified 2 files").And.Not.Contain("public class"));
        var expected = source.Replace("// keep", "// keep\r\n    services.AddScoped<global::App.Services.Report>();");
        Assert.That(File.ReadAllText(_program), Is.EqualTo(expected));
        Assert.That(File.ReadAllBytes(_program).AsSpan().StartsWith(Encoding.Unicode.Preamble), Is.True);
        var generated = File.ReadAllText(_destination);
        Assert.That(generated, Does.Contain("public Report(global::App.Clock clock, global::App.Logger logger)")
            .And.Contain("_clock = clock;").And.Contain("_logger = logger;"));
        Assert.That(generated, Is.EqualTo(generated.ReplaceLineEndings("\r\n")));
        await Dotnet(["build", "App.csproj", "-c", "Release", "--disable-build-servers", "-p:RestoreSources=" + _root, "-p:NuGetAudit=false"]);
        var resolved = await Dotnet(["bin/Release/net10.0/App.dll"]);
        Assert.That(resolved.Trim(), Is.EqualTo("App.Services.Report True"));
    }

    [TestCase("services.AddScoped<Clock>();\nservices.AddTransient<Clock>();")]
    [TestCase("services.AddScoped<Clock>();")]
    [TestCase("services.AddScoped<Clock>(_ => new Clock());")]
    [TestCase("if (true) services.AddScoped<Clock>();")]
    [TestCase("#if DEBUG\nservices.AddScoped<Clock>();\n#endif")]
    [TestCase("services.AddScoped<Missing>();")]
    [TestCase("services.AddTransient<Logger>();")]
    [TestCase("var alias = services;\nalias.AddScoped<Clock>();")]
    [TestCase("services.AddScoped<Clock>();\nvar other = new ServiceCollection();\nother.AddScoped<Clock>();")]
    public async Task UnsafeExample_LeavesBothPathsAlone(string replacement)
    {
        var source = replacement == Example
            ? Program + "\nvar other = new ServiceCollection();\nother.AddScoped<Clock>();"
            : Program.Replace(Example, replacement);
        File.WriteAllText(_program, source);
        await AssertNoWrites();
    }

    [TestCase("internal class Clock {}")]
    [TestCase("public class Clock { private Clock() {} }")]
    [TestCase("public class Clock {} namespace Services { public class Report {} }")]
    public async Task InaccessibleDependencyOrExistingType_Refuses(string clock)
    {
        File.WriteAllText(Path.Combine(_root, "Types.cs"), "namespace App { public class Logger {} " + clock + " }");
        await AssertNoWrites();
    }

    [TestCase("blocked")]
    [TestCase("exists")]
    [TestCase("reference")]
    [TestCase("custom")]
    [TestCase("unregistered")]
    [TestCase("duplicate")]
    public async Task InvalidRequest_RejectsEveryWrite(string reason)
    {
        var folder = Path.Combine(_root, "New Services");
        switch (reason)
        {
            case "blocked":
                File.WriteAllText(folder, "Keep");
                break;
            case "exists":
                Directory.CreateDirectory(folder);
                File.WriteAllText(_destination, "// Keep");
                break;
            case "reference":
                _arguments.RemoveRange(0, 4);
                break;
            case "custom":
                File.WriteAllText(Path.Combine(_root, "App.csproj"), Project.Replace("<ItemGroup>", "<ItemGroup><Compile Remove=\"New Services/**\" />"));
                break;
            case "unregistered":
                File.WriteAllText(_program, Program.Replace("services.AddSingleton<Logger>();", ""));
                break;
            case "duplicate":
                _arguments.Add("App.Clock");
                break;
        }

        await AssertNoWrites();
    }

    private async Task AssertNoWrites()
    {
        var before = Directory.GetFiles(_root, "*", SearchOption.AllDirectories).ToDictionary(path => path, File.ReadAllBytes);
        var output = await TestCli.Run(_root, [.. _arguments, "--apply"], 1);
        Assert.That(output, Is.Not.Empty.And.Not.Contain("Verified").And.Not.Contain("Unhandled exception"));
        Assert.That(Directory.GetFiles(_root, "*", SearchOption.AllDirectories), Is.EquivalentTo(before.Keys));
        foreach (var file in before)
        {
            Assert.That(File.ReadAllBytes(file.Key), Is.EqualTo(file.Value));
        }
    }

    private async Task<string> Dotnet(List<string> arguments)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = _root,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start) ?? throw new InvalidOperationException();
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        Assert.That(process.ExitCode, Is.Zero, await output + await error);
        return await output;
    }
}
