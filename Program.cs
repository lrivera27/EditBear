using System.Text;
using EditBear.Help;

const string helpCommandName = "help";
const string helpFlag = "--help";
const int success = 0;
const int invalidCommand = 1;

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
var missingCommand = arguments.Count == 0;
var requestedHelp = arguments is [helpCommandName]
    or [helpFlag]
    or [helpCommandName, helpFlag];

if (missingCommand || requestedHelp)
{
    var output = missingCommand ? Console.Error : Console.Out;
    var helpCommand = new HelpCommand(output);
    helpCommand.Run();
    return missingCommand ? invalidCommand : success;
}

Console.Error.WriteLine($"Unknown command '{arguments[0]}'. Use {helpFlag} to list commands.");
return invalidCommand;
