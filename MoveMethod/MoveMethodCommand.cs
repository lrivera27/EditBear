using EditBear.EditSource;
using EditBear.FileEdits;
using EditBear.Reporting;

namespace EditBear.MoveMethod;

internal class MoveMethodCommand(MoveMethodOrchestrator workflow)
{
    public int Run(IReadOnlyList<string> arguments, WriteSummary? summary)
    {
        if (arguments.Count is not (5 or 7) || arguments[^1] is not ("--preview" or "--apply")
            || !arguments[1].EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
            || !arguments[3].EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
            || arguments.Count == 7 && (arguments[4] is not ("--before" or "--after") || string.IsNullOrWhiteSpace(arguments[5])))
        {
            Console.Error.WriteLine("Usage: move-method Source.cs Method Destination.cs [--before|--after Method] --preview|--apply");
            return 1;
        }

        var request = new MoveMethodRequest
        {
            Source = arguments[1],
            Selector = arguments[2],
            Destination = arguments[3],
            Anchor = arguments.Count == 7 ? arguments[5] : string.Empty,
            Before = arguments[4] == "--before",
            Preview = arguments[^1] == "--preview",
        };
        var result = workflow.Orchestrate(request);
        string? report = null;
        if (summary != null)
        {
            var method = new MethodSelector(request.Selector).Method;
            report = summary.Format(result, $"moved method {method}");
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
