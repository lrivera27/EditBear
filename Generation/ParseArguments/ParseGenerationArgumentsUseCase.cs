namespace EditBear.Generation;

public class ParseGenerationArgumentsUseCase : IUseCase<List<string>, GenerationRequest>
{
    private const string Preview = "--preview";
    private const string Apply = "--apply";
    private const string Verify = "--verify";
    private const string Method = "--method";

    public Result<GenerationRequest> Execute(List<string> arguments)
    {
        // Bare class names print declarations without touching the filesystem
        var verb = arguments.FirstOrDefault();

        if (verb is not ("create-classes" or "extract-types" or "extract-enums" or "implement" or "create-service"))
            return PrintClasses(arguments);

        // Keep the legacy implementation shorthand equivalent to --apply
        var args = arguments[1..];

        if (verb == "implement" && args is [.., Apply, Verify])
            args.RemoveAt(args.Count - 1);

        // Only property implementations support a standalone verification
        var method = verb == "implement" && args.Contains(Method);
        var mode = ReadMode(verb, args, method);

        if (mode == null)
            return new Result<GenerationRequest>.Failure($"Usage: {verb} ... --preview|--apply");

        if (mode != GenerationMode.ImplicitApply)
            args.RemoveAt(args.Count - 1);

        if (args.Any(argument => argument is Preview or Apply or Verify))
            return new Result<GenerationRequest>.Failure("Usage: specify just one mode.");

        // Forward only the arguments owned by the selected workflow
        var request = new GenerationRequest
        {
            Verb = verb,
            Arguments = args,
            Mode = mode.Value,
            ImplementMethod = method
        };

        return new Result<GenerationRequest>.Success(request);
    }

    private Result<GenerationRequest> PrintClasses(List<string> arguments)
    {
        var request = new GenerationRequest
        {
            Verb = "create-classes",
            Arguments = arguments,
            Mode = GenerationMode.Print
        };

        return new Result<GenerationRequest>.Success(request);
    }

    private GenerationMode? ReadMode(string verb, List<string> args, bool method)
    {
        return args.LastOrDefault() switch
        {
            Preview => GenerationMode.Preview,
            Apply => GenerationMode.Apply,
            Verify when verb == "implement" && !method => GenerationMode.Verify,
            _ when verb == "extract-enums" && HasSingleSource(args) => GenerationMode.ImplicitApply,
            _ => null
        };
    }

    private bool HasSingleSource(List<string> args)
    {
        return args.Count(path => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)) == 1;
    }
}
