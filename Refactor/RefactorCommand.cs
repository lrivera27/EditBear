using EditBear.AddDependency;
using EditBear.Batch;
using EditBear.ChangeSignature;
using EditBear.EditSource;
using EditBear.ExtractInterface;
using EditBear.Rename;

namespace EditBear.Refactor;

internal class RefactorCommand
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
        var steps = new List<IRefactorStep>();
        var start = batch ? 1 : 0;
        for (var index = start; index <= end; index++)
        {
            if (index < end && (!batch || arguments[index] != "--then"))
            {
                continue;
            }

            var step = Parse(arguments[start..index]);
            if (step == null)
            {
                Console.Error.WriteLine("Invalid refactoring. Use COMMAND --help for its arguments.");
                return 1;
            }

            steps.Add(step);
            start = index + 1;
        }

        var preview = arguments[^1] == "--preview";
        var result = new RefactorOrchestrator().Orchestrate(steps, root, preview, references);
        var actions = new List<string>();
        if (result.Files.Succeeded && summary == null)
        {
            foreach (var outcome in result.Outcomes)
            {
                PrintPlan(outcome);
            }
        }
        else if (result.Files.Succeeded)
        {
            actions.AddRange(result.Outcomes.Select(Describe));
            var contracts = result.Outcomes.Select(item => item.Plan.InterfaceName).Where(name => name.Length > 0).Distinct().ToList();
            if (contracts.Count > 0)
            {
                Console.WriteLine($"Scope includes {string.Join(", ", contracts)} callers.");
            }
        }

        var report = summary?.Format(result.Files, string.Join(", then ", actions));
        return BatchCommand.Report(result.Files, Environment.CurrentDirectory, preview, report);
    }

    private static void PrintPlan(RefactorOutcome outcome)
    {
        var plan = outcome.Plan;
        if (outcome.Step is AddDependencyRequest)
        {
            Console.WriteLine($"Planned constructors: 1, call sites: {plan.Calls}.");
            return;
        }

        if (outcome.Step is not (RenameRequest or ChangeSignatureRequest))
        {
            return;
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
            ProjectEditRequest => WriteSummary.DescribeSteps(outcome.Edits),
            ExtractInterfaceRequest contract => $"extracted interface {contract.Name}",
            AddDependencyRequest dependency => AddDependencyCommand.Describe(dependency, outcome.Plan.Calls),
            RenameRequest rename => RenameCommand.Describe(outcome, rename.NewName),
            ChangeSignatureRequest { NewMethodName: { } name } method => RenameCommand.Describe(outcome, name)
                + ChangeSignatureCommand.DescribeWithRename(method, outcome.Plan),
            ChangeSignatureRequest signature => ChangeSignatureCommand.Describe(signature, outcome.Plan),
            _ => throw new InvalidOperationException("Unexpected refactoring result."),
        };
    }

    private static IRefactorStep? Parse(List<string> arguments)
    {
        return arguments switch
        {
            ["edit", _, ..] when EditSourceCommand.Parse(arguments, 1) is { } groups => new ProjectEditRequest { Groups = groups },
            ["extract-interface", ..] => ExtractInterfaceCommand.Parse(arguments),
            ["add-dependency" or "inject", ..] => AddDependencyCommand.Parse(arguments),
            ["rename", var selector, var name] => new RenameRequest { Selector = selector, NewName = name },
            ["change-signature" or "change-calls", ..] => ChangeSignatureCommand.Parse(arguments),
            _ => null,
        };
    }
}
