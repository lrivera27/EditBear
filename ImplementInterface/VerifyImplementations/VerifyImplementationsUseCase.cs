using System.Text;
using EditBear.FileEdits;

namespace EditBear.ImplementInterface;

internal class VerifyImplementationsUseCase
{
    public string Execute(ImplementInterfaceRequest request, ImplementationPlan plan)
    {
        var path = request.ContractPath;
        try
        {
            // New files were already verified by the shared class writer
            if (!request.Apply)
            {
                foreach (var output in plan.Sources)
                {
                    path = output.Key;
                    var expected = Encoding.UTF8.GetBytes(output.Value);
                    if (!FileContent.Matches(path, expected))
                    {
                        return $"Verification failed. '{path}' differs from the generated implementation.";
                    }
                }
            }

            path = request.ContractPath;
            var encoding = new UTF8Encoding(false, true);
            if (File.ReadAllText(path, encoding) != plan.ContractSource)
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
