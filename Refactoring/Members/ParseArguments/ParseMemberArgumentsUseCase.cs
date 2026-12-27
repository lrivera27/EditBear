namespace EditBear.Refactoring;

public class ParseMemberArgumentsUseCase : IUseCase<RefactoringStepRequest, MemberArguments>
{
    private const string Invalid = "Invalid refactoring. Use COMMAND --help for its arguments.";

    public Result<MemberArguments> Execute(RefactoringStepRequest request)
    {
        // Require a verb, selector and at least one change argument
        var arguments = request.Arguments;

        if (arguments.Count < 3)
            return new Result<MemberArguments>.Failure(Invalid);

        // Resolve wildcard count requirements and split the qualified selector
        var selector = ParseSelector(arguments, request.Apply);

        if (!selector.Wildcard && selector.Expected != null)
            return new Result<MemberArguments>.Failure(Invalid);

        var changes = selector.Expected == null ? arguments[2..] : arguments[2..^2];

        // Parse the primary change and any combined rename or replacement
        return ParseChanges(arguments[0], selector, changes);
    }

    private MemberSelector ParseSelector(List<string> arguments, bool apply)
    {
        var text = arguments[1];
        var parts = text.Split('(', 2);
        var dot = parts[0].LastIndexOf('.');

        return new MemberSelector
        {
            Text = text,
            Owner = dot > 0 ? parts[0][..dot] : null,
            Pattern = parts[0][(dot + 1)..],
            Signature = parts.Length == 2 ? parts[1].Replace(" ", "") : null,
            Expected = arguments[^2] == "--expect" ? arguments[^1] : null,
            RequireWildcardCount = apply && arguments[0] != "rename"
        };
    }

    private Result<MemberArguments> ParseChanges(string verb, MemberSelector selector, List<string> changes)
    {
        var options = new MemberArguments { Verb = verb, Selector = selector };

        switch (changes)
        {
            case [var name] when options.Verb == "rename":
                options.Rename = name;

                return new Result<MemberArguments>.Success(options);
            case ["--argument", var ordinal, "--replace", var from, var to, .. var rest] when options.Verb == "change-calls":
                changes = ["--replace-argument", ordinal, from, to, .. rest];

                break;
            case ["--thread", var parameter, "--from", var old] when options.Verb == "change-signature":
                options.Operation = "--thread";
                options.Value = parameter;
                options.From = old;

                return new Result<MemberArguments>.Success(options);
            case ["--group", var first, var declaration] when options.Verb == "change-signature":
                options.Operation = "--group";
                options.Value = first;
                options.Argument = declaration;

                return new Result<MemberArguments>.Success(options);
            case ["--add", var value, "--argument", var literal, .. var tail] when options.Verb == "change-signature":
                options.Operation = "--add";
                options.Value = value;
                options.Argument = literal;
                changes = tail;

                break;
            case ["--rename", var oldName, var newName, .. var remaining] when options.Verb == "change-signature":
                options.Operation = "--rename";
                options.Value = oldName;
                options.Argument = newName;
                changes = remaining;

                break;
            case ["--remove" or "--reorder", var input, .. var extras] when options.Verb == "change-signature":
                options.Operation = changes[0];
                options.Value = input;
                changes = extras;

                break;
            default:
                return new Result<MemberArguments>.Failure(Invalid);
        }

        while (changes.Count > 0)
        {
            switch (changes)
            {
                case ["--replace-argument", var number, var from, var to, .. var rest]
                    when options.Position == null && int.TryParse(number, out var position) && position > 0:
                    options.Position = position - 1;
                    options.From = from;
                    options.To = to;
                    changes = rest;

                    break;
                case ["--rename-method", var name, .. var tail] when options.Rename == null:
                    options.Rename = name;
                    changes = tail;

                    break;
                default:
                    return new Result<MemberArguments>.Failure(Invalid);
            }
        }

        return new Result<MemberArguments>.Success(options);
    }
}
