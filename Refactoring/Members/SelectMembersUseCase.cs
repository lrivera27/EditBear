using Microsoft.CodeAnalysis;
using System.Text.RegularExpressions;

namespace EditBear.Refactoring;

public class SelectMembersUseCase
{
    private const string Invalid = "Invalid refactoring. Use COMMAND --help for its arguments.";

    public Result<MemberRequest> Execute(RefactoringPlan plan, List<string> args)
    {
        var request = new MemberRequest();
        if (args.Count < 3)
        {
            return new Result<MemberRequest>.Failure(Invalid);
        }

        request.Verb = args[0];
        request.Selector = args[1];
        var expected = args[^2] == "--expect" ? args[^1] : null;
        var options = expected == null ? args[2..] : args[2..^2];
        var error = Parse(options, request);
        if (error != null)
        {
            return new Result<MemberRequest>.Failure(error);
        }

        var parts = request.Selector.Split('(', 2);
        var dot = parts[0].LastIndexOf('.');
        var name = parts[0][(dot + 1)..];
        var signature = parts.Length == 2 ? parts[1].Replace(" ", "") : null;
        var wildcard = name.Contains('*') || name.Contains('?');
        request.Pattern = name;
        if (!wildcard && expected != null || wildcard && request.Operation is "--thread" or "--group")
        {
            return new Result<MemberRequest>.Failure(Invalid);
        }

        if (request.Verb == "rename" && signature == null && !wildcard)
        {
            var types = plan.Owners(request.Selector);
            if (types.Count == 1)
            {
                request.Members.Add(types[0]);
                return new Result<MemberRequest>.Success(request);
            }
        }

        if (name.Length > 512 || name.Count(c => c == '*') > 1)
        {
            return new Result<MemberRequest>.Failure(Invalid);
        }

        if (dot <= 0 || signature == null && request.Verb != "rename" && request.Operation is not ("--thread" or "--group"))
        {
            return new Result<MemberRequest>.Failure(Invalid);
        }

        var owners = plan.Owners(parts[0][..dot]);
        if (owners.Count > 1)
        {
            var suggestions = owners.SelectMany(t => t.GetMembers()).Where(s => s.Name == name && Matches(s, signature));
            return new Result<MemberRequest>.Failure($"Ambiguous owner. Include the namespace. {string.Join(", ", suggestions)}");
        }

        if (owners.Count != 1)
        {
            return new Result<MemberRequest>.Failure("Could not find a unique owner. Include the namespace.");
        }

        var filter = "^" + Regex.Escape(name).Replace(@"\*", "(.*)").Replace(@"\?", ".") + "$";
        var candidates = owners[0].GetMembers().Where(s => !s.IsImplicitlyDeclared &&
            (s is IMethodSymbol { MethodKind: MethodKind.Ordinary } || request.Verb == "rename" && signature == null && s is IFieldSymbol or IPropertySymbol { IsIndexer: false }))
            .Where(s => Regex.IsMatch(s.Name, filter) && Matches(s, signature)).ToList();
        var duplicate = candidates.GroupBy(s => s.Name).FirstOrDefault(g => g.Count() > 1);
        if (duplicate != null)
        {
            return new Result<MemberRequest>.Failure($"Ambiguous method. Supply parameter types: {string.Join(", ", duplicate)}");
        }

        if (candidates.Count == 0)
        {
            return new Result<MemberRequest>.Failure($"Could not find C# member '{request.Selector}'.");
        }

        if (expected != null && expected != candidates.Count.ToString() || wildcard && plan.Apply && request.Verb != "rename" && expected == null)
        {
            return new Result<MemberRequest>.Failure($"Matched {candidates.Count} members. Check --expect.");
        }

        if (wildcard && request.Rename != null && (name.Contains('?') || name.Count(c => c == '*') != 1 || request.Rename.Count(c => c == '*') != 1))
        {
            return new Result<MemberRequest>.Failure(Invalid);
        }

        request.Members = candidates;
        if (wildcard)
        {
            plan.Messages.Add($"Matched {candidates.Count} members");
        }

        return new Result<MemberRequest>.Success(request);
    }

    private bool Matches(ISymbol symbol, string? signature)
    {
        if (signature == null)
        {
            return true;
        }

        if (symbol is not IMethodSymbol method)
        {
            return false;
        }

        var parameters = method.Parameters.Select(p => p.Type.ToDisplayString().Replace(" ", ""));
        var simple = method.Parameters.Select(p => p.Type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat).Replace(" ", ""));
        return signature == string.Join(",", parameters) + ")" || signature == string.Join(",", simple) + ")";
    }

    private string? Parse(List<string> options, MemberRequest request)
    {
        switch (options)
        {
            case [var name] when request.Verb == "rename":
                request.Rename = name;
                return null;
            case ["--argument", var ordinal, "--replace", var from, var to, .. var rest] when request.Verb == "change-calls":
                options = ["--replace-argument", ordinal, from, to, .. rest];
                break;
            case ["--thread", var parameter, "--from", var old] when request.Verb == "change-signature":
                request.Operation = "--thread";
                request.Value = parameter;
                request.From = old;
                return null;
            case ["--group", var first, var declaration] when request.Verb == "change-signature":
                request.Operation = "--group";
                request.Value = first;
                request.Argument = declaration;
                return null;
            case ["--add", var value, "--argument", var literal, .. var tail] when request.Verb == "change-signature":
                request.Operation = "--add";
                request.Value = value;
                request.Argument = literal;
                options = tail;
                break;
            case ["--rename", var oldName, var newName, .. var remaining] when request.Verb == "change-signature":
                request.Operation = "--rename";
                request.Value = oldName;
                request.Argument = newName;
                options = remaining;
                break;
            case ["--remove" or "--reorder", var input, .. var extras] when request.Verb == "change-signature":
                request.Operation = options[0];
                request.Value = input;
                options = extras;
                break;
            default:
                return Invalid;
        }

        while (options.Count > 0)
        {
            switch (options)
            {
                case ["--replace-argument", var number, var from, var to, .. var rest] when request.Position < 0 && int.TryParse(number, out var position) && position > 0:
                    request.Position = position - 1;
                    request.From = from;
                    request.To = to;
                    options = rest;
                    break;
                case ["--rename-method", var name, .. var tail] when request.Rename == null:
                    request.Rename = name;
                    options = tail;
                    break;
                default:
                    return Invalid;
            }
        }

        return null;
    }
}
