using EditBear.EditSource;
using EditBear.FileEdits;
using EditBear.Reporting;

namespace EditBear.MoveMethod;

internal class MoveMethodCommand(MoveMethodOrchestrator workflow)
{
    public int Run(List<string> arguments, WriteSummary? summary)
    {
        var tests = arguments[0] == "move-tests";
        var placement = arguments.Count >= 7 && arguments[^3] is "--before" or "--after";
        var destination = arguments.Count - (placement ? 4 : 2);
        if (destination < 3 || !tests && destination != 3 || arguments[^1] is not ("--preview" or "--apply")
            || !arguments[1].EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
            || !arguments[destination].EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
            || placement && string.IsNullOrWhiteSpace(arguments[^2]))
        {
            var methods = tests ? "Test [Test ...]" : "Method";
            Console.Error.WriteLine($"Usage: {arguments[0]} Source.cs {methods} Destination.cs [--before|--after Method] --preview|--apply");
            return 1;
        }

        var request = new MoveMethodRequest
        {
            Source = arguments[1],
            Selectors = arguments[2..destination],
            TestsOnly = tests,
            Destination = arguments[destination],
            Anchor = placement ? arguments[^2] : string.Empty,
            Before = placement && arguments[^3] == "--before",
            Preview = arguments[^1] == "--preview",
        };
        var result = workflow.Orchestrate(request);
        string? report = null;
        if (summary != null)
        {
            var moved = tests
                ? WriteSummary.Count(request.Selectors.Count, "test method")
                : $"method {new MethodSelector(request.Selectors[0]).Method}";
            report = summary.Format(result, $"moved {moved}");
        }

        return FileEditReport.Print(result, Environment.CurrentDirectory, request.Preview, report);
    }

    public static MoveMethodCommand Create()
    {
        var planSourceEdit = new PlanSourceEditUseCase();
        var planRemoval = new PlanMethodRemovalUseCase(planSourceEdit);
        var applyEdits = ApplyFileEditsUseCase.Create();
        var workflow = new MoveMethodOrchestrator(planRemoval, planSourceEdit, applyEdits);
        return new MoveMethodCommand(workflow);
    }
}
