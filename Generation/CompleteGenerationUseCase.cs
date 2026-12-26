using EditBear.Writing;

namespace EditBear.Generation;

public class CompleteGenerationUseCase(SourceWriter writer, GenerationRules rules)
{
    public Result<GenerationPlan> Execute(GenerationPlan plan, bool preview, bool verify)
    {
        try
        {
            var error = Complete(plan, preview, verify);

            return Result<GenerationPlan>.FromValidation(plan, error);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return new Result<GenerationPlan>.Failure(exception.Message);
        }
    }

    private string? Complete(GenerationPlan plan, bool preview, bool verify)
    {
        var conflict = rules.ValidatePaths(plan, verify);
        if (conflict != null)
        {
            return conflict;
        }

        if (verify)
        {
            return Verify(plan);
        }

        foreach (var existing in plan.Reused)
        {
            var changed = plan.Changes.Any(change => Path.GetFullPath(change.Path).Equals(existing.Key, StringComparison.OrdinalIgnoreCase));
            if (changed || writer.Read(existing.Key) != existing.Value)
            {
                return $"Conflicting extraction: {existing.Key}";
            }
        }

        var writeError = preview ? null : writer.Apply(plan.Changes);
        if (writeError != null)
        {
            return writeError;
        }

        if (!preview && plan.ContractPath != null && writer.Read(plan.ContractPath) != plan.OriginalContract)
        {
            return "Interface changed while writing.";
        }

        return null;
    }

    private string? Verify(GenerationPlan plan)
    {
        foreach (var change in plan.Changes)
        {
            var expected = System.Text.Encoding.UTF8.GetBytes(change.Text);
            var bytes = File.ReadAllBytes(change.Path);
            if (!bytes.AsSpan().SequenceEqual(expected))
            {
                return $"{change.Path} differs from expected output.";
            }
        }

        return null;
    }
}
