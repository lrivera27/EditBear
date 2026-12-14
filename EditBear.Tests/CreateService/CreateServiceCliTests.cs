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

    private const string InterfaceProgram = """
        using Microsoft.Extensions.DependencyInjection;
        using App;
        var services = new ServiceCollection();
            services.AddScoped<IClock, Clock>(); // keep
        services.AddScoped<Worker>();
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var worker = scope.ServiceProvider.GetRequiredService<Worker>();
        var contract = System.Type.GetType("App.Services.IReport", true);
        var report = scope.ServiceProvider.GetRequiredService(contract);
        var field = typeof(Worker).GetField("_report", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        System.Console.WriteLine(report.GetType().FullName + " " + object.ReferenceEquals(report, field.GetValue(worker)));
        """;

    private string SetUpConsumer()
    {
        var worker = Path.Combine(_root, "Worker.cs");
        File.WriteAllText(worker, "namespace App;\npublic class Worker\n{\n}\n", Encoding.UTF8);
        File.WriteAllText(Path.Combine(_root, "Types.cs"), "namespace App; public interface IClock {} public class Clock : IClock {}");
        File.WriteAllText(_program, InterfaceProgram.ReplaceLineEndings("\r\n"), Encoding.Unicode);
        _arguments = [.. _arguments[..9], "App.IClock", "--interface", "IReport", "--into", "App.Worker"];
        return worker;
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task CreateService_RegistersInterfaceAndInjectsTheSameScopedInstance(bool explicitReferences)
    {
        var worker = SetUpConsumer();
        if (!explicitReferences)
        {
            _arguments = _arguments[_arguments.IndexOf("create-service")..];
        }

        var programBytes = File.ReadAllBytes(_program);
        var workerBytes = File.ReadAllBytes(worker);
        var preview = await TestCli.Run(_root, [.. _arguments, "--preview"], 0);

        Assert.That(preview, Does.Contain("Program.cs").And.Contain("IReport.cs").And.Contain("Report.cs").And.Contain("Worker.cs"));
        Assert.That(File.ReadAllBytes(_program), Is.EqualTo(programBytes));
        Assert.That(File.ReadAllBytes(worker), Is.EqualTo(workerBytes));
        Assert.That(Directory.Exists(Path.GetDirectoryName(_destination)), Is.False);

        var output = await TestCli.Run(_root, ["--summary", .. _arguments, "--apply"], 0);

        Assert.That(output, Does.Contain("Verified 4 files").And.Not.Contain("public class"));
        var expected = InterfaceProgram.Replace("// keep", "// keep\n    services.AddScoped<global::App.Services.IReport, global::App.Services.Report>();");
        AssertUnicode(_program, expected);
        AssertUnicode(_destination, "namespace App.Services;\n\npublic class Report : IReport\n{\n}\n");
        AssertUnicode(Path.Combine(_root, "New Services", "IReport.cs"), "namespace App.Services;\n\npublic interface IReport\n{\n}\n");
        const string injected = """
            namespace App;
            public class Worker
            {
                private readonly global::App.Services.IReport _report;

                public Worker(global::App.Services.IReport report)
                {
                    _report = report;
                }
            }
            """;
        var bytes = Encoding.UTF8.GetBytes(injected.ReplaceLineEndings("\n") + "\n");
        Assert.That(File.ReadAllBytes(worker), Is.EqualTo(Encoding.UTF8.GetPreamble().Concat(bytes)));

        await Dotnet(["build", "App.csproj", "-c", "Release", "--disable-build-servers", "-p:RestoreSources=" + _root, "-p:NuGetAudit=false"]);
        var resolved = await Dotnet(["bin/Release/net10.0/App.dll"]);
        Assert.That(resolved.Trim(), Is.EqualTo("App.Services.Report True"));
    }

    private const string WebProgram = """
        using App;
        var builder = WebApplication.CreateBuilder(args);
            builder.Services.AddScoped<IClock, Clock>(); // keep
        builder.Services.AddScoped<Worker>();
        var app = builder.Build();
        using var scope = app.Services.CreateScope();
        var worker = scope.ServiceProvider.GetRequiredService<Worker>();
        var contract = System.Type.GetType("App.Services.IReport", true)!;
        var report = scope.ServiceProvider.GetRequiredService(contract);
        var field = typeof(Worker).GetField("_report", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        System.Console.WriteLine(report.GetType().FullName + " " + object.ReferenceEquals(report, field.GetValue(worker)));
        """;

    private string SetUpWeb(string source)
    {
        const string project = """
            <Project Sdk="Microsoft.NET.Sdk.Web">
              <PropertyGroup>
                <TargetFramework>net10.0</TargetFramework>
                <Nullable>enable</Nullable>
                <ImplicitUsings>enable</ImplicitUsings>
              </PropertyGroup>
            </Project>
            """;
        var worker = SetUpConsumer();
        File.WriteAllText(Path.Combine(_root, "App.csproj"), project);
        File.WriteAllText(_program, source.ReplaceLineEndings("\r\n"), Encoding.Unicode);
        var framework = Path.GetDirectoryName(_arguments[1]) ?? throw new DirectoryNotFoundException();
        _arguments.InsertRange(0, ["--reference", Path.Combine(framework, "Microsoft.AspNetCore.dll"),
            "--reference", Path.Combine(framework, "Microsoft.Extensions.Hosting.Abstractions.dll")]);
        return worker;
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task WebService_ResolvesTheInjectedScopedInstanceWithoutStartingTheHost(bool explicitReferences)
    {
        var worker = SetUpWeb(WebProgram);
        if (!explicitReferences)
        {
            _arguments = _arguments[_arguments.IndexOf("create-service")..];
        }

        var original = File.ReadAllBytes(worker);
        var preview = await TestCli.Run(_root, [.. _arguments, "--preview"], 0);

        Assert.That(preview, Does.Contain("Program.cs").And.Contain("IReport.cs").And.Contain("Worker.cs"));
        AssertUnicode(_program, WebProgram);
        Assert.That(File.ReadAllBytes(worker), Is.EqualTo(original));
        Assert.That(Directory.Exists(Path.GetDirectoryName(_destination)), Is.False);

        var output = await TestCli.Run(_root, ["--summary", .. _arguments, "--apply"], 0);

        Assert.That(output, Does.Contain("Verified 4 files"));
        var expected = WebProgram.Replace("// keep", "// keep\n    builder.Services.AddScoped<global::App.Services.IReport, global::App.Services.Report>();");
        AssertUnicode(_program, expected);
        await Dotnet(["build", "App.csproj", "-c", "Release", "--disable-build-servers", "-p:RestoreSources=" + _root, "-p:NuGetAudit=false"]);
        var resolved = await Dotnet(["bin/Release/net10.0/App.dll"]);
        Assert.That(resolved.Trim(), Is.EqualTo("App.Services.Report True"));
    }

    [TestCase("using App;", "using App;\nusing Clock = App.Clock;")]
    [TestCase("CreateBuilder(args)", "CreateBuilder()")]
    [TestCase("var worker =", "var second = WebApplication.CreateBuilder(args);\nvar worker =")]
    [TestCase("var worker =", "var second = builder.Build();\nvar worker =")]
    [TestCase("var app = builder.Build();", "var app = true ? builder.Build() : null;")]
    [TestCase("builder.Services.AddScoped<Worker>();", "var alias = builder.Services;\nalias.AddScoped<Worker>();")]
    [TestCase("builder.Services.AddScoped<Worker>();", "if (true) builder.Services.AddScoped<Worker>();")]
    [TestCase("builder.Services.AddScoped<Worker>();", "builder.Services.AddScoped<Worker>(_ => new Worker());")]
    [TestCase("builder.Services.AddScoped<Worker>();", "builder.Services.AddSingleton<Worker>();")]
    [TestCase("// keep", "// keep\nbuilder.Services.AddScoped<IClock, Clock>();")]
    public async Task WebService_RejectsUnverifiedStartupBeforeWriting(string original, string replacement)
    {
        SetUpWeb(WebProgram.Replace(original, replacement));

        await AssertNoWrites();
    }

    private static void AssertUnicode(string path, string expected)
    {
        var bytes = Encoding.Unicode.GetBytes(expected.ReplaceLineEndings("\r\n"));
        Assert.That(File.ReadAllBytes(path), Is.EqualTo(Encoding.Unicode.GetPreamble().Concat(bytes)));
    }

    [TestCase("services.AddScoped<Worker>();", "")]
    [TestCase("services.AddScoped<Worker>();", "services.AddSingleton<Worker>();")]
    [TestCase("services.AddScoped<Worker>();", "services.AddScoped<Worker>();\nservices.AddScoped<Worker>();")]
    [TestCase("services.AddScoped<Worker>();", "services.AddScoped<Worker>(_ => new Worker());")]
    [TestCase("services.AddScoped<Worker>();", "services.AddScoped<Worker>();\nWorker caller = new();")]
    [TestCase("services.AddScoped<IClock, Clock>();", "services.AddScoped<Clock>();")]
    [TestCase("services.AddScoped<IClock, Clock>();", "if (true) services.AddScoped<IClock, Clock>();")]
    [TestCase("services.AddScoped<IClock, Clock>();", "services.AddScoped<IClock, Clock>();\nservices.AddScoped<IClock, Clock>();")]
    [TestCase("services.BuildServiceProvider()", "true ? services.BuildServiceProvider() : null")]
    [TestCase("var worker = scope.ServiceProvider.", "using var other = new ServiceCollection().BuildServiceProvider();\nvar worker = other.")]
    public async Task InterfaceRegistration_RejectsUnsupportedFlow(string original, string replacement)
    {
        SetUpConsumer();
        File.WriteAllText(_program, InterfaceProgram.Replace(original, replacement), Encoding.Unicode);

        await AssertNoWrites();
    }

    [TestCase("public class Worker {} public class Caller { Worker value = new Worker(); }")]
    [TestCase("public class Worker {} public class Caller { Worker value = new(); }")]
    [TestCase("public class Worker { public Worker(string value) {} }")]
    [TestCase("public partial class Worker {}")]
    [TestCase("public class Worker { string _report; }")]
    public async Task InterfaceRegistration_RejectsUnsafeConsumer(string source)
    {
        var worker = SetUpConsumer();
        File.WriteAllText(worker, "namespace App; " + source);

        await AssertNoWrites();
    }

    [Test]
    public async Task InterfaceRegistration_RejectsATypeThatWouldShadowAnImport()
    {
        SetUpConsumer();
        File.WriteAllText(Path.Combine(_root, "Shadow.cs"),
            "namespace Other { public interface IReport {} } namespace App.Services { using Other; class View { IReport value; } }");

        await AssertNoWrites();
    }

    [Test]
    public async Task InterfaceRegistration_RejectsExistingInterfaceFile()
    {
        SetUpConsumer();
        var directory = Directory.CreateDirectory(Path.Combine(_root, "New Services"));
        File.WriteAllText(Path.Combine(directory.FullName, "IReport.cs"), "// Preserve");

        await AssertNoWrites();
    }

    [Test]
    public async Task InterfaceRegistration_ReadOnlyConsumerPreventsAllWrites()
    {
        var worker = SetUpConsumer();
        File.SetAttributes(worker, FileAttributes.ReadOnly);
        try
        {
            await AssertNoWrites();
        }
        finally
        {
            File.SetAttributes(worker, FileAttributes.Normal);
        }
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
                // An explicit but incomplete list must not be supplemented from the shared runtime
                _arguments.RemoveRange(2, 2);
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
