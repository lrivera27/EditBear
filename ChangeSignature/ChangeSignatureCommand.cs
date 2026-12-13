using EditBear.Batch;
using EditBear.EditSource;

namespace EditBear.ChangeSignature;

internal static class ChangeSignatureCommand
{
    public static ChangeSignatureRequest? Parse(List<string> arguments)
    {
        if (arguments.Count < 4 || !new MethodSelector(arguments[1]).HasSignature)
        {
            return null;
        }

        var request = new ChangeSignatureRequest { Selector = arguments[1] };
        switch (arguments)
        {
            case ["change-signature", _, "--add", var parameter, "--argument", var argument]:
                request.Operation = MethodEdit.AddParameter;
                request.Parameter = parameter;
                request.Argument = argument;
                break;
            case ["change-signature", _, "--remove", var remove]:
                request.Operation = MethodEdit.RemoveParameter;
                request.Parameter = remove;
                break;
            case ["change-signature", _, "--rename", var oldName, var newName]:
                request.Operation = MethodEdit.RenameParameter;
                request.Parameter = oldName;
                request.Argument = newName;
                break;
            case ["change-signature", _, "--reorder", var order]:
                request.Operation = MethodEdit.Reorder;
                request.Parameter = order;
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

    public static string Describe(ChangeSignatureRequest request, SignaturePlan plan)
    {
        var selector = new MethodSelector(request.Selector);
        var name = $"{selector.Owner}.{selector.Method}";
        var calls = WriteSummary.Count(plan.Calls, "call");
        var action = request.Operation switch
        {
            MethodEdit.AddParameter => $"added a parameter to {name}",
            MethodEdit.RemoveParameter => $"removed {request.Parameter} from {name}",
            MethodEdit.RenameParameter => $"renamed {request.Parameter} to {request.Argument} in {name}",
            MethodEdit.Reorder => $"reordered parameters of {name}",
            _ => $"updated {calls} to {name}",
        };
        if (request.Operation != MethodEdit.ReplaceArgument && plan.Calls > 0)
        {
            action += $" and updated {calls}";
        }

        return action;
    }
}
