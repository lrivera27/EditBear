using Microsoft.CodeAnalysis;
using System.Text.RegularExpressions;

namespace EditBear.Refactoring;

public class SelectMembersUseCase : IUseCase<SelectMembersRequest, MemberSelection>
{
    private const string Invalid = "Invalid refactoring. Use COMMAND --help for its arguments.";
    private const int MaximumPatternLength = 512;

    public Result<MemberSelection> Execute(SelectMembersRequest request)
    {
        // Restrict grouping and threading to a single named method
        var options = request.Options;
        var selector = options.Selector;
        var pattern = selector.Pattern;
        var signature = selector.Signature;

        if (selector.Wildcard && options.Operation is "--thread" or "--group")
            return new Result<MemberSelection>.Failure(Invalid);

        // Prefer an exact type match over an owner-qualified member
        var renameByName = options.Verb == "rename" && signature == null;

        if (renameByName && !selector.Wildcard && request.Project.Owners(selector.Text) is [var type])
            return Selected(request.Project, [type]);

        // Resolve the declaring type before expanding any wildcard
        if (pattern.Length > MaximumPatternLength || pattern.Count(c => c == '*') > 1)
            return new Result<MemberSelection>.Failure(Invalid);

        var requiresSignature = options.Verb != "rename" && options.Operation is not ("--thread" or "--group");

        if (selector.Owner == null || requiresSignature && signature == null)
            return new Result<MemberSelection>.Failure(Invalid);

        var owners = request.Project.Owners(selector.Owner);

        if (owners.Count > 1)
        {
            var suggestions = owners
                .SelectMany(t => t.GetMembers())
                .Where(s => s.Name == pattern && Matches(s, signature));

            return new Result<MemberSelection>.Failure($"Ambiguous owner. Include the namespace. {string.Join(", ", suggestions)}");
        }

        if (owners.Count != 1)
            return new Result<MemberSelection>.Failure("Could not find a unique owner. Include the namespace.");

        // Reject ambiguous overloads before checking wildcard counts and rename captures
        var candidates = Candidates(owners[0], pattern, signature, renameByName);
        var error = ValidateMatches(options, candidates);

        if (error != null)
            return new Result<MemberSelection>.Failure(error);

        // Keep symbols tied to the snapshot in which they were resolved
        return Selected(request.Project, candidates);
    }

    private Result<MemberSelection> Selected(RefactoringProject project, List<ISymbol> members)
    {
        var selection = new MemberSelection { Project = project, Members = members };

        return new Result<MemberSelection>.Success(selection);
    }

    private List<ISymbol> Candidates(INamedTypeSymbol owner, string pattern, string? signature, bool renameByName)
    {
        var escaped = Regex
            .Escape(pattern)
            .Replace(@"\*", "(.*)")
            .Replace(@"\?", ".");
        var filter = "^" + escaped + "$";

        return owner
            .GetMembers()
            .Where(symbol => !symbol.IsImplicitlyDeclared)
            .Where(symbol =>
            {
                var ordinary = symbol is IMethodSymbol { MethodKind: MethodKind.Ordinary };
                var dataMember = symbol is IFieldSymbol or IPropertySymbol { IsIndexer: false };

                return ordinary || renameByName && dataMember;
            })
            .Where(symbol => Regex.IsMatch(symbol.Name, filter) && Matches(symbol, signature))
            .ToList();
    }

    private bool Matches(ISymbol symbol, string? signature)
    {
        if (signature == null)
            return true;

        if (symbol is not IMethodSymbol method)
            return false;

        var parameters = method.Parameters.Select(p => p.Type
            .ToDisplayString()
            .Replace(" ", ""));
        var simple = method.Parameters.Select(p => p.Type
            .ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)
            .Replace(" ", ""));

        return signature == string.Join(",", parameters) + ")" || signature == string.Join(",", simple) + ")";
    }

    private string? ValidateMatches(MemberArguments options, List<ISymbol> candidates)
    {
        var duplicate = candidates
            .GroupBy(s => s.Name)
            .FirstOrDefault(g => g.Count() > 1);

        if (duplicate != null)
            return $"Ambiguous method. Supply parameter types: {string.Join(", ", duplicate)}";

        var selector = options.Selector;

        if (candidates.Count == 0)
            return $"Could not find C# member '{selector.Text}'.";

        var wrongCount = selector.Expected != null && selector.Expected != candidates.Count.ToString();
        var missingCount = selector.Wildcard && selector.RequireWildcardCount && selector.Expected == null;

        if (wrongCount || missingCount)
            return $"Matched {candidates.Count} members. Check --expect.";

        if (!selector.Wildcard || options.Rename == null)
            return null;

        var pattern = selector.Pattern;
        var singleCapture = !pattern.Contains('?') && pattern.Count(c => c == '*') == 1;
        var singleSubstitution = options.Rename.Count(c => c == '*') == 1;

        return singleCapture && singleSubstitution ? null : Invalid;
    }
}
