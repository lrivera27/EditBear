namespace EditBear.Help;

public class HelpCommand(ResolveHelpUseCase resolveHelp, TextWriter output, TextWriter error)
{
    public int Run(List<string> arguments)
    {
        try
        {
            // Resolve all requested topics before printing any sections
            var result = resolveHelp.Execute(arguments);

            if (result is Result<string>.Failure failure)
            {
                var message = failure.Error.ReplaceLineEndings();
                error.WriteLine(message);

                return 1;
            }

            if (result is Result<string>.Success success)
            {
                var text = success.Value.ReplaceLineEndings();
                output.WriteLine(text);
            }

            return 0;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return CommandFailure.Unexpected(exception, error);
        }
    }
}
