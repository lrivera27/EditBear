using Microsoft.CodeAnalysis;

namespace EditBear.Refactoring;

public class ChangeMembersUseCase(
    MemberRelations relations,
    MemberChangeRules rules,
    MemberDeclarations declarations,
    MemberUses uses,
    MemberSummary summary) : IUseCase<MemberChangeRequest, RefactoringStepResult>
{
    public Result<RefactoringStepResult> Execute(MemberChangeRequest request)
    {
        // Record the wildcard scope once for the entire batch
        var step = new RefactoringStepResult();
        var counts = new MemberCounts();
        var selection = request.Selection;

        if (request.Options.Selector.Wildcard)
            step.Messages.Add($"Matched {selection.Members.Count} members");

        // Finish each member before inspecting the next so the first error wins
        foreach (var member in selection.Members)
        {
            // Check the destination and every related contract
            var target = Target(request, member);
            var error = rules.Validate(target);

            if (error != null)
                return new Result<RefactoringStepResult>.Failure($"{member}: {error}");

            // Rewrite related declarations and parameter references
            var declared = declarations.Plan(target);

            if (declared is not Result<DeclarationChanges>.Success { Value: var definitions })
                return Failure(member, declared);

            // Match bound callers and retain the names that must be checked after editing
            var used = uses.Plan(target);

            if (used is not Result<UsageChanges>.Success { Value: var references })
                return Failure(member, used);

            // Combine only complete plans in declaration and usage order
            step.Edits.AddRange(definitions.Edits);
            step.Edits.AddRange(references.Edits);
            step.Checks.AddRange(references.Checks);
            step.Messages.AddRange(definitions.Messages);
            counts.Declarations += definitions.Count;
            counts.Calls += references.Calls;
            counts.Other += references.Other;
            counts.Replacements += references.Replacements;
        }

        // Describe the whole batch for preview and verified summaries
        var message = summary.Message(counts);
        var action = summary.Action(request, counts);
        step.Messages.Add(message);
        step.Summary.Add(action);

        return new Result<RefactoringStepResult>.Success(step);
    }

    private MemberTarget Target(MemberChangeRequest request, ISymbol member)
    {
        var selection = request.Selection;

        return new MemberTarget
        {
            Project = selection.Project,
            Options = request.Options,
            Member = member,
            Family = relations.Family(selection.Project, member),
            Destination = Destination(request.Options.Selector.Pattern, request.Options.Rename, member.Name)
        };
    }

    private string? Destination(string pattern, string? rename, string name)
    {
        var index = pattern.IndexOf('*');

        if (index < 0)
            return rename;

        var length = name.Length - pattern.Length + 1;
        var capture = name.Substring(index, length);

        return rename?.Replace("*", capture);
    }

    private Result<RefactoringStepResult> Failure<T>(ISymbol member, Result<T> result) where T : notnull
    {
        var failure = result.PropagateFailure<RefactoringStepResult>();

        return new Result<RefactoringStepResult>.Failure($"{member}: {failure.Error}");
    }
}
