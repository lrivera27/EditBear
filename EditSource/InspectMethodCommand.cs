namespace EditBear.EditSource;

internal class InspectMethodCommand
{
    public int Run(IReadOnlyList<string> arguments)
    {
        if (arguments.Count is < 2 or > 3)
        {
            Console.Error.WriteLine("Usage: inspect File.cs|File.vb [MethodName]");
            return 1;
        }

        var result = new InspectSourceUseCase().Execute(arguments[1], arguments.Count == 3 ? arguments[2] : null);
        if (result.Error.Length > 0)
        {
            Console.Error.WriteLine(result.Error);
            return 1;
        }

        Console.WriteLine(result.RemainingSource);
        return 0;
    }
}
