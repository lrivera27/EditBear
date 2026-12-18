using EditBear.EditSource;
using EditBear.FileEdits;
using EditBear.Reporting;
using EditBear.ResolveSymbol;

namespace EditBear.Refactor;

internal class RefactorCommand(RefactorOrchestrator workflow)
{
    public int Run(List<string> arguments, WriteSummary? summary, List<string> references)
    {
        var batch = arguments[0] == "refactor";
        if (arguments.Count < 3 || arguments[^1] is not ("--apply" or "--preview"))
        {
            Console.Error.WriteLine("Supply a refactoring and end with --preview or --apply.");
            return 1;
        }

        var hasRoot = arguments[^3] == "--root";
        var root = hasRoot ? arguments[^2] : ".";
        var end = arguments.Count - (hasRoot ? 3 : 1);
        var preview = arguments[^1] == "--preview";
        var steps = new List<IRefactorStep>();
        var start = batch ? 1 : 0;
        for (var index = start; index <= end; index++)
        {
            if (index < end && (!batch || arguments[index] != "--then"))
            {
                continue;
            }

            var argumentsForStep = arguments[start..index];
            var step = Parse(argumentsForStep, preview);
            if (step == null)
            {
                Console.Error.WriteLine("Invalid refactoring. Use COMMAND --help for its arguments.");
                return 1;
            }

            steps.Add(step);
            start = index + 1;
        }

        var result = workflow.Orchestrate(steps, root, preview, references);
        if (result.Files.Succeeded)
        {
            foreach (var outcome in result.Outcomes)
            {
                outcome.Plan.Context.ForEach(Console.WriteLine);
                if (summary == null)
                {
                    PrintPlan(outcome);
                }
            }
        }

        if (!result.Files.Succeeded || summary == null)
        {
            return FileEditReport.Print(result.Files, Environment.CurrentDirectory, preview);
        }

        var contracts = result.Outcomes.Select(item => item.Plan.InterfaceName).Where(name => name.Length > 0).Distinct().ToList();
        if (contracts.Count > 0)
        {
            Console.WriteLine($"Scope includes {string.Join(", ", contracts)} callers.");
        }

        var descriptions = result.Outcomes.Select(Describe);
        var actions = string.Join(", then ", descriptions);
        var report = summary.Format(result.Files, actions);
        return FileEditReport.Print(result.Files, Environment.CurrentDirectory, preview, report);
    }

    public static RefactorCommand Create()
    {
        var resolveTargets = new ResolveEditTargetsUseCase();
        var planChanges = new PlanSourceChangesUseCase();
        var resolveSymbol = new ResolveSymbolUseCase();
        var extractInterface = new ExtractInterfaceUseCase();
        var addDependency = new AddDependencyUseCase();
        var sharedDependency = new SharedDependencyUseCase();
        var changeSignature = new ChangeSignatureUseCase();
        var rename = new RenameUseCase();
        var applyEdits = ApplyFileEditsUseCase.Create();

        var workflow = new RefactorOrchestrator(
            resolveTargets,
            planChanges,
            resolveSymbol,
            extractInterface,
            addDependency,
            sharedDependency,
            changeSignature,
            rename,
            applyEdits);
        return new RefactorCommand(workflow);
    }

    private static void PrintPlan(RefactorOutcome outcome)
    {
        var plan = outcome.Plan;
        if (outcome.Step is ProjectEditRequest)
        {
            FileEditReport.PrintMatches(outcome.Edits);
            return;
        }

        if (outcome.Step is AddDependencyRequest or SharedDependencyRequest)
        {
            var constructors = outcome.Step is SharedDependencyRequest ? plan.Declarations : 1;
            Console.WriteLine($"Planned constructors: {constructors}, call sites: {plan.Calls}.");
            return;
        }

        if (outcome.Step is not (RenameRequest or ChangeSignatureRequest))
        {
            return;
        }

        if (outcome.Step is RenameRequest { Pattern: not null } rename)
        {
            var count = WriteSummary.Count(outcome.SelectedMembers, "member");
            Console.WriteLine($"Matched {count} for '{rename.Selector}'.");
        }

        if (plan.ParameterSources.Count > 0)
        {
            var sources = plan.ParameterSources.Distinct();
            Console.WriteLine($"Forwarding from {string.Join(", ", sources)}.");
        }

        var scope = plan.InterfaceName.Length == 0 ? string.Empty : $" Scope includes {plan.InterfaceName} callers.";
        var uses = outcome.OtherUses == 0 ? string.Empty : $", other uses: {outcome.OtherUses}";
        var onlyReplacements = outcome.Step is ChangeSignatureRequest { Operation: MethodEdit.ReplaceArgument, NewMethodName: null };
        var replacements = plan.Replacements == 0 || onlyReplacements ? string.Empty : $", replaced arguments: {plan.Replacements}";
        Console.WriteLine($"Planned declarations: {plan.Declarations}, call sites: {plan.Calls}{uses}{replacements}.{scope}");
    }

    private static string Describe(RefactorOutcome outcome)
    {
        return outcome.Step switch
        {
            ProjectEditRequest => WriteSummary.DescribeEdits(outcome.Edits),
            ExtractInterfaceRequest contract => $"extracted interface {contract.Name}",
            SharedDependencyRequest shared => AddDependencyCommand.Describe(shared, outcome.Plan.Calls),
            AddDependencyRequest dependency => AddDependencyCommand.Describe(dependency, outcome.Plan.Calls),
            RenameRequest rename => RenameCommand.Describe(outcome, rename.NewName),
            ChangeSignatureRequest { NewMethodName: { } name } method => RenameCommand.Describe(outcome, name)
                + ChangeSignatureCommand.DescribeWithRename(method, outcome.Plan),
            ChangeSignatureRequest signature => ChangeSignatureCommand.Describe(signature, outcome.Plan),
            _ => throw new InvalidOperationException("Unexpected refactoring result."),
        };
    }

    private static IRefactorStep? Parse(List<string> arguments, bool preview)
    {
        return arguments switch
        {
            ["edit", _, ..] when EditSourceCommand.Parse(arguments, 1, preview) is { } groups => new ProjectEditRequest { Groups = groups },
            ["extract-interface", ..] => ExtractInterfaceCommand.Parse(arguments),
            ["add-dependency" or "inject", ..] => AddDependencyCommand.Parse(arguments),
            ["rename", ..] => RenameCommand.Parse(arguments),
            ["change-signature" or "change-calls", ..] => ChangeSignatureCommand.Parse(arguments),
            _ => null,
        };
    }
}
