namespace EditBear.Help;

public class HelpCommand(
    ResolveCommandHelpUseCase resolveCommandHelp,
    ResolveEditHelpUseCase resolveEditHelp,
    TextWriter output,
    TextWriter error)
{
    public int Run(List<string> arguments)
    {
        try
        {
            // Resolve the entire list of commands or identify the requested edit options
            var resolved = resolveCommandHelp.Execute(arguments);

            if (resolved is not Result<ResolveCommandHelpResult>.Success { Value: var help })
                return ReportFailure(resolved);

            if (help.EditOptions.Count == 0)
                return Print(help.Text);

            // Check every option before printing any section
            var options = resolveEditHelp.Execute(help.EditOptions);

            if (options is Result<string>.Success success)
                return Print(success.Value);

            return ReportFailure(options);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return CommandFailure.Unexpected(exception, error);
        }
    }

    private int Print(string text)
    {
        var message = text.ReplaceLineEndings();
        output.WriteLine(message);

        return 0;
    }

    private int ReportFailure<T>(Result<T> result) where T : notnull
    {
        var failure = result.PropagateFailure<T>();
        var message = failure.Error.ReplaceLineEndings();
        error.WriteLine(message);

        return 1;
    }
}
