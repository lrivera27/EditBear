using EditBear.FileEdits;

namespace EditBear.EditSource;

internal class InspectMethodCommand
{
    public int Run(IReadOnlyList<string> arguments)
    {
        if (arguments.Count != 3 || !arguments[1].EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine("Usage: inspect File.cs MethodName");
            return 1;
        }

        try
        {
            var source = FileContent.Decode(File.ReadAllBytes(arguments[1]), out _);
            if (!CSharpMethod.TryFind(source, arguments[2], out var method, out var error))
            {
                Console.Error.WriteLine(error);
                return 1;
            }

            Console.WriteLine(method.ToString());
            return 0;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Console.Error.WriteLine($"Could not inspect '{arguments[1]}'. {exception.Message}");
            return 1;
        }
    }
}
