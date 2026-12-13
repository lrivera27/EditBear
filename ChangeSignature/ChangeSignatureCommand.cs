using EditBear.Batch;
using EditBear.EditSource;

namespace EditBear.ChangeSignature;

internal class ChangeSignatureCommand
{
    public int Run(List<string> arguments)
    {
        if (arguments.Count is not (7 or 9) || arguments[2] != "--add" || arguments[4] != "--argument"
            || arguments.Count == 9 && arguments[6] != "--root" || arguments[^1] is not ("--preview" or "--apply"))
        {
            Console.Error.WriteLine("Usage: change-signature 'Type.Method(int)' --add 'bool flag' --argument false [--root Directory] --preview|--apply");
            return 1;
        }

        var request = new ChangeSignatureRequest
        {
            Selector = new MethodSelector(arguments[1]),
            Parameter = arguments[3],
            Argument = arguments[5],
            Directory = arguments.Count == 9 ? arguments[7] : ".",
            Preview = arguments[^1] == "--preview",
        };
        var files = new BatchOrchestrator().Orchestrate(request, out var plan);
        if (files.Succeeded)
        {
            Console.WriteLine($"Planned declarations: {plan.Declarations}, call sites: {plan.Calls}.");
        }

        return BatchCommand.Report(files, Environment.CurrentDirectory, request.Preview);
    }
}
