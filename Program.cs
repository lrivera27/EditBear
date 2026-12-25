using System.Text;
using EditBear.Discovery;
using EditBear.Help;

namespace EditBear;

internal class Program
{
    private const int InvalidCommand = 1;

    public static int Main(string[] args)
    {
        var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        if (Console.IsInputRedirected)
        {
            Console.InputEncoding = utf8;
        }

        if (Console.IsOutputRedirected || Console.IsErrorRedirected)
        {
            Console.OutputEncoding = utf8;
        }

        var arguments = args.ToList();
        var requestedHelp = arguments is []
            or [HelpCommand.Name or HelpCommand.Flag]
            or [HelpCommand.Name or DiscoveryCommand.MapName or DiscoveryCommand.FocusName, HelpCommand.Flag]
            or [HelpCommand.Name or HelpCommand.Flag, DiscoveryCommand.MapName or DiscoveryCommand.FocusName];

        if (requestedHelp)
        {
            var helpCommand = new HelpCommand(Console.Out, Console.Error);
            return helpCommand.Run(arguments);
        }

        if (arguments[0] is DiscoveryCommand.FindName or DiscoveryCommand.FocusName or DiscoveryCommand.MapName)
        {
            var input = Console.IsInputRedirected ? Console.In : null;
            var factory = new DiscoveryCommandFactory();
            var discoveryCommand = factory.Create(input, Console.Out, Console.Error);
            return discoveryCommand.Run(arguments);
        }

        Console.Error.WriteLine($"Unknown command '{arguments[0]}'. Use {HelpCommand.Flag} to list commands.");
        return InvalidCommand;
    }
}
