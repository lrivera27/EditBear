using EditBear.FileEdits;

namespace EditBear.InspectSource;

internal class InspectMethodCommand
{
    public int Run(IReadOnlyList<string> arguments)
    {
        if (arguments.Count < 2)
        {
            Console.Error.WriteLine("Usage: inspect File.cs [--outline] [Method ...] [Other.vb ...]");
            return 1;
        }

        var inspect = new InspectSourceUseCase();
        var index = 1;
        while (index < arguments.Count)
        {
            var first = index == 1;
            var path = arguments[index++];
            var selectors = new List<string?>();
            if (index < arguments.Count && arguments[index] == "--outline")
            {
                selectors.Add(null);
                index++;
            }

            while (index < arguments.Count && !SourceFiles.IsSource(arguments[index]))
            {
                selectors.Add(arguments[index++]);
            }

            var result = inspect.Execute(path, selectors);
            if (result.RemainingSource.Length > 0)
            {
                if (!first || index < arguments.Count)
                {
                    Console.WriteLine(path);
                }

                Console.WriteLine(result.RemainingSource);
            }

            if (result.Error.Length > 0)
            {
                Console.Error.WriteLine($"{path}: {result.Error}");
                return 1;
            }
        }

        return 0;
    }
}
