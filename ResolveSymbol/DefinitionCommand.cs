using System.Globalization;
using Microsoft.CodeAnalysis;

namespace EditBear.ResolveSymbol;

internal class DefinitionCommand(DefinitionUseCase definition)
{
    public int Run(List<string> arguments, List<string> references)
    {
        if (arguments is not [_, var file, var lineText, var columnText]
            || !int.TryParse(lineText, NumberStyles.None, CultureInfo.InvariantCulture, out var line) || line < 1
            || !int.TryParse(columnText, NumberStyles.None, CultureInfo.InvariantCulture, out var column) || column < 1)
        {
            Console.Error.WriteLine("Usage: definition File.cs line column (both start at 1).");
            return 1;
        }

        if (!file.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) || !File.Exists(file))
        {
            Console.Error.WriteLine($"Choose an existing C# file. Received '{file}'.");
            return 1;
        }

        var lookup = definition.Execute(file, line, column, references);
        if (lookup.Resolution is not { } resolved)
        {
            Console.Error.WriteLine(lookup.Error);
            return 1;
        }

        return Report(resolved.Target);
    }

    private static int Report(ISymbol target)
    {
        var signature = target.ToDisplayString();
        if (target.Locations.Any(location => location.IsInMetadata))
        {
            Console.WriteLine($"Metadata {signature} (no source location)");
            return 0;
        }

        var locations = target.Locations.Where(location => location.IsInSource).ToList();
        if (locations.Count == 0)
        {
            Console.Error.WriteLine($"No source location for '{signature}'. Choose an explicit method or type.");
            return 1;
        }

        foreach (var location in locations)
        {
            var span = location.GetLineSpan();
            var path = Path.GetRelativePath(Environment.CurrentDirectory, span.Path);
            var start = span.StartLinePosition;
            Console.WriteLine($"Definition {path}:{start.Line + 1}:{start.Character + 1}  {signature}");
        }

        return 0;
    }
}
