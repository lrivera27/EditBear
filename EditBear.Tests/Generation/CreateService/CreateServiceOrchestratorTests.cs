using EditBear.Generation;
using EditBear.Writing;
using NUnit.Framework;

namespace EditBear.Tests.Generation.CreateService;

[TestFixture]
[NonParallelizable]
public class CreateServiceOrchestratorTests
{
    private const string Project = """
        <Project Sdk="Microsoft.NET.Sdk">
          <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
          <ItemGroup><FrameworkReference Include="Microsoft.AspNetCore.App" /></ItemGroup>
        </Project>
        """;
    private const string Composition = """
        using Microsoft.Extensions.DependencyInjection;
        using App;
        var services = new ServiceCollection();
        services.AddScoped<Clock>();
        services.AddScoped<IStore, Store>();
        services.AddScoped<Worker>();
        var provider = services.BuildServiceProvider();
        """;
    private const string Types = """
        namespace App;
        public class Clock {}
        public interface IStore {}
        public class Store : IStore {}
        """;
    private const string WebProject = """
        <Project Sdk="Microsoft.NET.Sdk.Web">
          <PropertyGroup>
            <TargetFramework>net10.0</TargetFramework>
            <ImplicitUsings>enable</ImplicitUsings>
          </PropertyGroup>
        </Project>
        """;
    private const string WebComposition = """
        using App;
        var builder = WebApplication.CreateBuilder(args);
        builder.Services.AddScoped<IStore, Store>();
        builder.Services.AddScoped<Worker>();
        var app = builder.Build();
        """;
    private const string Worker = "namespace App;\npublic class Worker\n{\n}\n";
    private const string ExpectedConcreteService =
        "namespace Reports;\r\n\r\npublic class Report\r\n{\r\n" +
        "    private readonly global::App.Worker _worker;\r\n" +
        "    private readonly global::App.Clock _clock;\r\n\r\n" +
        "    public Report(global::App.Worker worker, global::App.Clock clock)\r\n    {\r\n" +
        "        _worker = worker;\r\n        _clock = clock;\r\n    }\r\n}\r\n";
    private const string ExpectedWorker =
        "namespace App;\npublic class Worker\n{\n" +
        "    private readonly global::Reports.IReport _report;\n\n" +
        "    public Worker(global::Reports.IReport report)\n    {\n        _report = report;\n    }\n}\n";
    private const string ExampleError = "Expected one direct registration and an unused class name.";
    private const string DependencyError = "Use distinct registered concrete dependencies.";
    private const string InterfaceError = "Expected a fresh interface and a registered consumer with the same lifetime.";
    private const string ConsumerError = "Choose a nonpartial consumer with an implicit parameterless constructor in a separate file.";
    private const string OptionsError = "Expected --inject dependencies or --interface Name --into Consumer.";
    private string originalDirectory = string.Empty;
    private string temporaryDirectory = string.Empty;

    [SetUp]
    public void SetUp()
    {
        originalDirectory = Environment.CurrentDirectory;
        temporaryDirectory = Directory.CreateTempSubdirectory().FullName;
        Environment.CurrentDirectory = temporaryDirectory;
        File.WriteAllText("App.csproj", Project);
        File.WriteAllText("Program.cs", Composition.ReplaceLineEndings("\n"));
        File.WriteAllText("Services.cs", Types);
        File.WriteAllText("Worker.cs", Worker);
    }

    [TearDown]
    public void TearDown()
    {
        Environment.CurrentDirectory = originalDirectory;
        Directory.Delete(temporaryDirectory, true);
    }

    [Test]
    public void ConcreteServiceUsesTheExampleLifetimeAndRequestedDependencyOrder()
    {
        // Arrange
        var sut = CreateOrchestrator();
        var program = Path.GetFullPath("Program.cs");
        File.WriteAllText("Program.cs", Composition.ReplaceLineEndings("\r\n"));

        // Act
        var result = sut.Orchestrate(["Report.cs", "Reports", "--like", "Program.cs", "App.Clock", "--inject", "App.Worker", "App.Clock"]);

        // Assert
        Assert.That(result, Is.TypeOf<Result<GenerationPlan>.Success>());
        var plan = ((Result<GenerationPlan>.Success)result).Value;
        Assert.That(plan.ServiceName, Is.EqualTo("Report"));
        Assert.That(plan.Changes, Has.Count.EqualTo(2));
        Assert.That(plan.Changes[0].Path, Is.EqualTo(program));
        Assert.That(plan.Changes[0].Text, Does.Contain("services.AddScoped<Clock>();\r\nservices.AddScoped<global::Reports.Report>();\r\nservices.AddScoped<IStore, Store>();"));
        Assert.That(plan.Changes[1].Path, Is.EqualTo("Report.cs"));
        Assert.That(plan.Changes[1].EncodingSource, Is.EqualTo(program));
        Assert.That(plan.Changes[1].Text, Is.EqualTo(ExpectedConcreteService));
        Assert.That(File.Exists("Report.cs"), Is.False);
    }

    [Test]
    public void InterfaceServiceAddsTheContractAndInjectsTheConsumerWithoutWriting()
    {
        // Arrange
        var sut = CreateOrchestrator();
        var program = Path.GetFullPath("Program.cs");
        var worker = Path.GetFullPath("Worker.cs");

        // Act
        var result = sut.Orchestrate(["Report.cs", "Reports", "--like", "Program.cs", "App.IStore", "--interface", "IReport", "--into", "App.Worker"]);

        // Assert
        Assert.That(result, Is.TypeOf<Result<GenerationPlan>.Success>());
        var plan = ((Result<GenerationPlan>.Success)result).Value;
        Assert.That(plan.Changes, Has.Count.EqualTo(4));
        Assert.That(plan.Changes[0].Path, Is.EqualTo(program));
        Assert.That(plan.Changes[0].Text, Does.Contain("services.AddScoped<IStore, Store>();\nservices.AddScoped<global::Reports.IReport, global::Reports.Report>();\n"));
        Assert.That(plan.Changes[1].Path, Is.EqualTo("IReport.cs"));
        Assert.That(plan.Changes[1].Text, Is.EqualTo("namespace Reports;\n\npublic interface IReport\n{\n}\n"));
        Assert.That(plan.Changes[2].Path, Is.EqualTo("Report.cs"));
        Assert.That(plan.Changes[2].Text, Is.EqualTo("namespace Reports;\n\npublic class Report : IReport\n{\n}\n"));
        Assert.That(plan.Changes[3].Path, Is.EqualTo(worker));
        Assert.That(plan.Changes[3].Original, Is.EqualTo(Worker));
        Assert.That(plan.Changes[3].Text, Is.EqualTo(ExpectedWorker));
        Assert.That(File.ReadAllText("Worker.cs"), Is.EqualTo(Worker));
        Assert.That(File.Exists("IReport.cs"), Is.False);
    }

    [Test]
    public void WebRegistrationUsesTheApplicationBuildersServiceCollection()
    {
        // Arrange
        var sut = CreateOrchestrator();
        File.WriteAllText("App.csproj", WebProject);
        File.WriteAllText("Program.cs", WebComposition);

        // Act
        var result = sut.Orchestrate(["Report.cs", "Reports", "--like", "Program.cs", "App.IStore", "--interface", "IReport", "--into", "App.Worker"]);

        // Assert
        Assert.That(result, Is.TypeOf<Result<GenerationPlan>.Success>());
        var plan = ((Result<GenerationPlan>.Success)result).Value;
        Assert.That(plan.Changes[0].Text, Does.Contain("builder.Services.AddScoped<global::Reports.IReport, global::Reports.Report>();"));
    }

    [Test]
    public void WebProjectsRejectConcreteInjection()
    {
        // Arrange
        var sut = CreateOrchestrator();
        File.WriteAllText("App.csproj", WebProject);
        File.WriteAllText("Program.cs", WebComposition);

        // Act
        var result = sut.Orchestrate(["Report.cs", "Reports", "--like", "Program.cs", "App.Worker", "--inject", "App.Worker"]);

        // Assert
        Assert.That(result, Is.TypeOf<Result<GenerationPlan>.Failure>());
        Assert.That(((Result<GenerationPlan>.Failure)result).Error, Is.EqualTo(OptionsError));
    }

    [TestCase("../Report.cs Reports --like Program.cs App.Clock --inject App.Clock", "Choose a new class name within the project.")]
    [TestCase("Report.cs Reports --like Missing.cs App.Clock --invalid App.Clock", "Composition source missing.")]
    [TestCase("Report.cs Reports --like Program.cs App.Missing --invalid App.Clock", ExampleError)]
    [TestCase("Clock.cs Reports --like Program.cs App.Clock --invalid App.Clock", ExampleError)]
    [TestCase("Report.cs Reports --like Program.cs App.Clock --invalid App.Clock", OptionsError)]
    [TestCase("Report.cs Reports --like Program.cs App.Clock --inject App.Clock App.Clock", DependencyError)]
    [TestCase("Report.cs Reports --like Program.cs App.Clock --inject App.IStore", DependencyError)]
    [TestCase("Report.cs Reports --like Program.cs App.IStore --interface IStore --into App.Worker", InterfaceError)]
    [TestCase("Report.cs Reports --like Program.cs App.IStore --interface IReport --into App.Missing", InterfaceError)]
    public void RejectsTheFirstInvalidInput(string command, string expected)
    {
        // Arrange
        var sut = CreateOrchestrator();
        var arguments = command
            .Split(' ')
            .ToList();

        // Act
        var result = sut.Orchestrate(arguments);

        // Assert
        Assert.That(result, Is.TypeOf<Result<GenerationPlan>.Failure>());
        Assert.That(((Result<GenerationPlan>.Failure)result).Error, Is.EqualTo(expected));
    }

    [Test]
    public void ConsumerMustMatchTheExampleLifetime()
    {
        // Arrange
        var sut = CreateOrchestrator();
        var mismatched = Composition.Replace("services.AddScoped<Worker>();", "services.AddSingleton<Worker>();");
        File.WriteAllText("Program.cs", mismatched);

        // Act
        var result = sut.Orchestrate(["Report.cs", "Reports", "--like", "Program.cs", "App.IStore", "--interface", "IReport", "--into", "App.Worker"]);

        // Assert
        Assert.That(result, Is.TypeOf<Result<GenerationPlan>.Failure>());
        Assert.That(((Result<GenerationPlan>.Failure)result).Error, Is.EqualTo(InterfaceError));
    }

    [Test]
    public void RejectsUnsupportedProjectBeforeLookingUpCompositionFile()
    {
        // Arrange
        var sut = CreateOrchestrator();
        File.WriteAllText("App.csproj", Project.Replace("net10.0", "net9.0"));

        // Act
        var result = sut.Orchestrate(["Report.cs", "Reports", "--like", "Missing.cs", "App.Clock", "--inject", "App.Clock"]);

        // Assert
        Assert.That(result, Is.TypeOf<Result<GenerationPlan>.Failure>());
        Assert.That(((Result<GenerationPlan>.Failure)result).Error, Is.EqualTo("Expected a default net10.0 SDK project."));
    }

    [TestCase("public partial class Worker {}")]
    [TestCase("public class Worker() {}")]
    [TestCase("public class Worker { public Worker() {} }")]
    public void RejectsConsumersWithoutAnImplicitConstructorSite(string declaration)
    {
        // Arrange
        var sut = CreateOrchestrator();
        File.WriteAllText("Worker.cs", "namespace App;\n" + declaration);

        // Act
        var result = sut.Orchestrate(["Report.cs", "Reports", "--like", "Program.cs", "App.IStore", "--interface", "IReport", "--into", "App.Worker"]);

        // Assert
        Assert.That(result, Is.TypeOf<Result<GenerationPlan>.Failure>());
        Assert.That(((Result<GenerationPlan>.Failure)result).Error, Is.EqualTo(ConsumerError));
    }

    [Test]
    public void RejectsDuplicateRegistrationsBeforeMatchingTheExample()
    {
        // Arrange
        var sut = CreateOrchestrator();
        var duplicate = Composition.Replace("services.AddScoped<Worker>();", "services.AddTransient<Clock>();");
        File.WriteAllText("Program.cs", duplicate);

        // Act
        var result = sut.Orchestrate(["Report.cs", "Reports", "--like", "Program.cs", "App.Clock", "--inject", "App.Clock"]);

        // Assert
        Assert.That(result, Is.TypeOf<Result<GenerationPlan>.Failure>());
        Assert.That(((Result<GenerationPlan>.Failure)result).Error, Is.EqualTo(ExampleError));
    }

    [Test]
    public void RejectsAnInjectionThatFailsCompilation()
    {
        // Arrange
        var sut = CreateOrchestrator();
        File.WriteAllText("Worker.cs", "namespace App;\npublic class Worker\n{\n    private int _report;\n}\n");

        // Act
        var result = sut.Orchestrate(["Report.cs", "Reports", "--like", "Program.cs", "App.IStore", "--interface", "IReport", "--into", "App.Worker"]);

        // Assert
        Assert.That(result, Is.TypeOf<Result<GenerationPlan>.Failure>());
        Assert.That(((Result<GenerationPlan>.Failure)result).Error, Does.Contain("CS0102"));
    }

    private CreateServiceOrchestrator CreateOrchestrator()
    {
        var rules = new GenerationRules();
        var writer = new SourceWriter();
        var project = new GenerationCompilation(writer, []);
        var parse = new ParseCreateServiceArgumentsUseCase(rules);
        var loadProject = new LoadServiceProjectUseCase(project);
        var readRegistrations = new ReadServiceRegistrationsUseCase();
        var resolveService = new ResolveServiceUseCase(rules);
        var planService = new PlanServiceUseCase(rules);
        var checkPlan = new CheckGenerationPlanUseCase();

        return new CreateServiceOrchestrator(parse, loadProject, readRegistrations, resolveService, planService, checkPlan);
    }
}
