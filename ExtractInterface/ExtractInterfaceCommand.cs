using EditBear.Batch;

namespace EditBear.ExtractInterface;

internal class ExtractInterfaceCommand
{
    public int Run(List<string> arguments, WriteSummary? summary)
    {
        if (arguments is not [_, var source, var contract, "--preview" or "--apply"]
            || !contract.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) || !IsSibling(source, contract))
        {
            Console.Error.WriteLine("Usage: extract-interface Model.cs IModel.cs --preview|--apply (new file beside the class)");
            return 1;
        }

        var preview = arguments[^1] == "--preview";
        var name = Path.GetFileNameWithoutExtension(contract);
        var result = new ExtractInterfaceUseCase().Execute(source, name, preview);
        var report = summary?.Format(result, $"extracted interface {name}");
        return BatchCommand.Report(result, Directory.GetCurrentDirectory(), preview, report);
    }

    private static bool IsSibling(string source, string contract)
    {
        if (Path.GetFileName(contract) == contract)
        {
            return true;
        }

        if (contract.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Contains(".."))
        {
            return false;
        }

        try
        {
            var sourceDirectory = Path.GetDirectoryName(Path.GetFullPath(source));
            var contractDirectory = Path.GetDirectoryName(Path.GetFullPath(contract));
            var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            return string.Equals(sourceDirectory, contractDirectory, comparison);
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or NotSupportedException)
        {
            return false;
        }
    }
}
