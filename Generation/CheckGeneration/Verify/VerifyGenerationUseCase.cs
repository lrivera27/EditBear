using System.Text;

namespace EditBear.Generation;

public class VerifyGenerationUseCase : IUseCase<GenerationPlan, GenerationPlan>
{
    public Result<GenerationPlan> Execute(GenerationPlan plan)
    {
        try
        {
            // Check exact UTF-8 bytes, including line endings and any preamble
            foreach (var change in plan.Changes)
            {
                var expected = Encoding.UTF8.GetBytes(change.Text);
                var bytes = File.ReadAllBytes(change.Path);

                var identical = bytes
                    .AsSpan()
                    .SequenceEqual(expected);

                if (!identical)
                    return new Result<GenerationPlan>.Failure($"{change.Path} differs from expected output.");
            }

            return new Result<GenerationPlan>.Success(plan);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return new Result<GenerationPlan>.Failure(error.Message);
        }
    }
}
