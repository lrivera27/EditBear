using EditBear.Batch;
using EditBear.EditSource;

namespace EditBear.ChangeSignature;

internal class ChangeSignatureCommand
{
    public int Run(List<string> arguments)
    {
        var request = Parse(arguments);
        if (request == null)
        {
            Console.Error.WriteLine("Usage: change-signature 'Type.Method(int)' --add 'bool flag' --argument false [--root Directory] --preview|--apply");
            Console.Error.WriteLine("       rename Type.Method NewName [--root Directory] --preview|--apply");
            Console.Error.WriteLine("       change-calls 'Type.Method(int)' --argument 1 --replace 25 50 [--root Directory] --preview|--apply");
            return 1;
        }

        var files = new ChangeSignatureUseCase().Execute(request, out var plan);
        if (files.Succeeded)
        {
            var scope = plan.InterfaceName.Length == 0 ? string.Empty : $" Scope includes {plan.InterfaceName} callers.";
            Console.WriteLine($"Planned declarations: {plan.Declarations}, call sites: {plan.Calls}.{scope}");
        }

        return BatchCommand.Report(files, Environment.CurrentDirectory, request.Preview);
    }

    private static ChangeSignatureRequest? Parse(List<string> arguments)
    {
        if (arguments.Count < 4 || arguments[^1] is not ("--preview" or "--apply"))
        {
            return null;
        }

        var hasRoot = arguments[^3] == "--root";
        var request = new ChangeSignatureRequest
        {
            Selector = new MethodSelector(arguments[1]),
            Directory = hasRoot ? arguments[^2] : ".",
            Preview = arguments[^1] == "--preview",
        };
        var count = arguments.Count - (hasRoot ? 3 : 1);
        switch (arguments.GetRange(0, count))
        {
            case ["change-signature", _, "--add", var parameter, "--argument", var argument]:
                request.Operation = MethodEdit.AddParameter;
                request.Parameter = parameter;
                request.Argument = argument;
                break;
            case ["rename", _, var name]:
                request.Operation = MethodEdit.Rename;
                request.NewName = name;
                break;
            case ["change-calls", _, "--argument", var position, "--replace", var oldValue, var newValue]
                when SourceChange.TryParseCount(position, out var number):
                request.Operation = MethodEdit.ReplaceArgument;
                request.ArgumentIndex = number - 1;
                request.OldArgument = oldValue;
                request.Argument = newValue;
                break;
            default:
                return null;
        }

        return request;
    }
}
