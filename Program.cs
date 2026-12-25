using System.Text;
using EditBear.Find;
using EditBear.Help;

const string findCommandName = "find";
const string helpCommandName = "help";
const string helpFlag = "--help";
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
var showOverview = arguments is []
    or [helpCommandName]
    or [helpFlag]
    or [helpCommandName, helpFlag];

if (showOverview)
{
    var helpCommand = new HelpCommand(Console.Out, Console.Error);
    return helpCommand.Run(arguments);
}

if (arguments[0] == findCommandName)
{
    var readSourceFile = new ReadSourceFileUseCase();
    var findClass = new FindClassUseCase();
    var findCommand = new FindCommand(readSourceFile, findClass, Console.Out, Console.Error);
    return findCommand.Run(arguments);
}

Console.Error.WriteLine($"Unknown command '{arguments[0]}'. Use {helpFlag} to list commands.");
return invalidCommand;
