using EditBear.Writing;

namespace EditBear.Generation;

public class ApplyGenerationUseCase(SourceWriter writer) : IUseCase<GenerationPlan, GenerationPlan>
{
    public Result<GenerationPlan> Execute(GenerationPlan plan)
    {
        try
        {
            // The writer verifies the planned bytes for every changed file
            var error = writer.Apply(plan.Changes);

            if (error != null)
                return new Result<GenerationPlan>.Failure(error);

            // Generated properties must still match the interface that supplied them
            if (plan.ContractPath != null && writer.Read(plan.ContractPath) != plan.OriginalContract)
                return new Result<GenerationPlan>.Failure("Interface changed while writing.");

            return new Result<GenerationPlan>.Success(plan);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return new Result<GenerationPlan>.Failure(error.Message);
        }
    }
}
