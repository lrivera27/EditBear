using System.Text.RegularExpressions;

namespace EditBear.Refactoring;

public class ParseDependencyUseCase : IUseCase<RefactoringStepRequest, ParseDependencyResult>
{
    private const string Invalid = "Invalid dependency parameters.";
    private const string EnvironmentKey = @"^[a-zA-Z_][a-zA-Z_0-9]*\z";

    public Result<ParseDependencyResult> Execute(RefactoringStepRequest request)
    {
        // Locate the dependency after the target class or the shared marker
        var args = request.Arguments;
        var shared = args.IndexOf("--shared");

        if (args.Count < 4 || shared >= args.Count - 1)
            return new Result<ParseDependencyResult>.Failure(Invalid);

        // Separate the two sets of options before resolving any constructors
        var options = shared >= 2 ? Shared(request.Project, args, shared) : Forwarded(request.Project, args);

        if (options == null)
            return new Result<ParseDependencyResult>.Failure(Invalid);

        return new Result<ParseDependencyResult>.Success(options);
    }

    private ParseDependencyResult? Shared(RefactoringProject project, List<string> args, int shared)
    {
        var options = args[(shared + 2)..];
        var create = options is ["--create", ..];

        if (create)
            options = options[1..];

        var selection = new ResolveDependencyTargetsRequest
        {
            Project = project,
            Names = args[1..shared],
            Shared = true
        };

        var type = args[shared + 1];

        if (options is [] or ["--context"])
        {
            return new ParseDependencyResult
            {
                Selection = selection,
                Type = type,
                Create = create,
                Usage = new ReadTestUsageRequest { Project = project },
                Context = options.Count != 0
            };
        }

        if (options is not ["--context", "--test-usage", .. var inputs])
            return null;

        if (inputs is not [.. var values, "--fixture", var name, var key])
            return TestOptions(selection, type, create, inputs, null);

        if (!project.Identifier(name) || !Regex.IsMatch(key, EnvironmentKey))
            return null;

        selection.FixtureName = name;
        var fixture = new FixtureOptions { Project = project, Name = name, Key = key };

        return TestOptions(selection, type, create, values, fixture);
    }

    private ParseDependencyResult? TestOptions(
        ResolveDependencyTargetsRequest selection,
        string type,
        bool create,
        List<string> inputs,
        FixtureOptions? fixture)
    {
        if (inputs.Count is < 1 or > 2 || inputs.Any(value => value.StartsWith("--") || value.Length == 0))
            return null;

        if (inputs
            .Distinct()
            .Count() != inputs.Count)
            return null;

        var usage = new ReadTestUsageRequest { Project = selection.Project, Inputs = inputs, RequireHelper = fixture != null };

        return new ParseDependencyResult
        {
            Selection = selection,
            Type = type,
            Create = create,
            Context = true,
            Usage = usage,
            Fixture = fixture
        };
    }

    private ParseDependencyResult? Forwarded(RefactoringProject project, List<string> args)
    {
        if (args[3..] is not ["--argument", var expression, .. var extras])
            return null;

        var parts = expression.Split('.');

        if (parts.Length > 2 || parts.Any(part => !project.Identifier(part)))
            return null;

        int? position = null;
        string? documentation = null;

        while (extras.Count > 0)
        {
            switch (extras)
            {
                case ["--position", var number, .. var rest] when position == null && int.TryParse(number, out var ordinal) && ordinal > 0:
                    position = ordinal - 1;
                    extras = rest;

                    break;
                case ["--param-doc", var doc, .. var rest] when documentation == null && !string.IsNullOrWhiteSpace(doc) && !doc.Any(char.IsControl):
                    documentation = doc;
                    extras = rest;

                    break;
                default:
                    return null;
            }
        }

        var selection = new ResolveDependencyTargetsRequest { Project = project, Names = [args[1]] };

        return new ParseDependencyResult
        {
            Selection = selection,
            Type = args[2],
            Usage = new ReadTestUsageRequest { Project = project },
            Argument = expression,
            Position = position,
            Documentation = documentation
        };
    }
}
