using EditBear.Writing;

namespace EditBear.Generation;

public class ApplyGenerationUseCase(SourceWriter writer) : IUseCase<GenerationPlan, List<WriteOutcome>>
{
    public Result<List<WriteOutcome>> Execute(GenerationPlan plan)
    {
        // Keep verified writes visible if a later destination fails
        var written = writer.Apply(plan.Changes);

        if (written is not Result<List<WriteOutcome>>.Success { Value: var verified } || plan.ContractPath == null)
            return written;

        try
        {
            // Generated properties must still match the interface that supplied them
            var current = writer.Read(plan.ContractPath);

            if (current != plan.OriginalContract)
                return new Result<List<WriteOutcome>>.Failure("Interface changed while writing.", verified);

            return written;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return new Result<List<WriteOutcome>>.Failure(error.Message, verified);
        }
    }
}
