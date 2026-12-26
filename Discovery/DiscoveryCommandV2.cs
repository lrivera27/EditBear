using System.Diagnostics;
using EditBear.Discovery.Symbols;

namespace EditBear.Discovery;

public class DiscoveryCommandV2(
    ParseNameLookupUseCaseV2 parseNameLookup,
    NameLookupOrchestratorV2 nameLookupOrchestratorV2,
    TextWriter output,
    TextWriter error)
{
    private const int Success = 0;
    private const int Failure = 1;

    public int Run(List<string> arguments)
    {
        try
        {
            // Parse the names, search path and options
            var request = parseNameLookup.Execute(arguments);

            // Run the name lookup and report its matches
            var matches = nameLookupOrchestratorV2.Orchestrate(request);

            return Report(matches);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Trace.TraceError("Unexpected name lookup failure: {0}", exception);

            return ReportError("Name lookup failed unexpectedly.");
        }
    }

    private int Report(Result<LookupResult> matches)
    {
        if (matches is Result<LookupResult>.Success success)
        {
            output.Write(success.Value.Text);

            return Success;
        }

        if (matches is Result<LookupResult>.Failure failure)
        {
            return ReportFailure(failure);
        }

        throw new UnreachableException();
    }

    private int ReportFailure(Result<LookupResult>.Failure failure)
    {
        if (failure.PartialOutput != null)
        {
            output.Write(failure.PartialOutput);
        }

        return ReportError(failure.Error);
    }

    private int ReportError(string message)
    {
        error.WriteLine(message);

        return Failure;
    }
}
