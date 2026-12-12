using System.Text;

namespace EditBear.ImplementInterface;

internal class VerifyImplementationsUseCase
{
    public string Execute(string contractPath, ImplementationPlan plan)
    {
        var path = contractPath;
        try
        {
            foreach (var output in plan.Sources)
            {
                path = output.Key;
                var expected = Encoding.UTF8.GetBytes(output.Value);
                if (!File.ReadAllBytes(path).AsSpan().SequenceEqual(expected))
                {
                    return $"Verification failed. '{path}' differs from the generated implementation.";
                }
            }

            path = contractPath;
            if (File.ReadAllText(path, new UTF8Encoding(false, true)) != plan.ContractSource)
            {
                return $"Verification failed. '{path}' changed during generation.";
            }

            return string.Empty;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return $"Could not verify '{path}'. {exception.Message}";
        }
    }
}
