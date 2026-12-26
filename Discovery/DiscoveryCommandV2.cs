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
            var parsed = parseNameLookup.Execute(arguments);

            if (parsed is not Result<LookupRequest>.Success { Value: var request })
            {
                return ReportFailure(parsed);
            }

            // Run the name lookup and report its matches
            var outcome = nameLookupOrchestratorV2.Orchestrate(request);

            if (outcome is not Result<LookupResult>.Success { Value: var report })
            {
                return ReportFailure(outcome);
            }

            output.Write(report.Text);

            return Success;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Trace.TraceError("Unexpected name lookup failure: {0}", exception);

            return ReportError("Name lookup failed unexpectedly.");
        }
    }

    private int ReportFailure<T>(Result<T> outcome) where T : notnull
    {
        if (outcome is not Result<T>.Failure failure)
        {
            throw new UnreachableException();
        }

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
