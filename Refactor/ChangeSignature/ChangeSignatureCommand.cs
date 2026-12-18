using EditBear.EditSource;
using EditBear.Reporting;

namespace EditBear.Refactor;

internal static class ChangeSignatureCommand
{
    public static ChangeSignatureRequest? Parse(List<string> arguments)
    {
        if (arguments is ["change-signature", var target, "--group", var first, var declaration]
            && declaration.Split(' ', StringSplitOptions.RemoveEmptyEntries) is [var type, var name])
        {
            return new ChangeSignatureRequest
            {
                Selector = target,
                Operation = MethodEdit.GroupParameters,
                GroupStart = first,
                Parameter = type,
                AddedParameterName = name,
            };
        }

        if (arguments is ["change-signature", var method, "--thread", var parameterName, "--from", var value])
        {
            return new ChangeSignatureRequest
            {
                Selector = method,
                Operation = MethodEdit.ThreadParameter,
                AddedParameterName = parameterName,
                Argument = value,
            };
        }

        if (arguments.Count < 4 || !new MethodSelector(arguments[1]).HasSignature)
        {
            return null;
        }

        var request = new ChangeSignatureRequest { Selector = arguments[1] };
        while (arguments.Count >= 4)
        {
            if (request.NewMethodName == null && arguments is [.., "--rename-method", var methodName])
            {
                request.NewMethodName = methodName;
                arguments = arguments[..^2];
                continue;
            }

            if (request.Replacement == null && arguments is ["change-signature", .., "--replace-argument", var index, var from, var to]
                && SourceChange.ParseCount(index) is int ordinal)
            {
                request.Replacement = new ArgumentReplacement { Index = ordinal - 1, OldValue = from, NewValue = to };
                arguments = arguments[..^4];
                continue;
            }

            break;
        }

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
                when SourceChange.ParseCount(position) is int number:
                request.Operation = MethodEdit.ReplaceArgument;
                request.Replacement = new ArgumentReplacement { Index = number - 1, OldValue = oldValue, NewValue = newValue };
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
            MethodEdit.ThreadParameter => $"threaded {request.AddedParameterName} into {name}",
            MethodEdit.RemoveParameter => $"removed {request.Parameter} from {name}",
            MethodEdit.RenameParameter => $"renamed {request.Parameter} to {request.Argument} in {name}",
            MethodEdit.GroupParameters => $"grouped parameters of {name} into {request.Parameter}",
            MethodEdit.Reorder => $"reordered parameters of {name}",
            _ => $"updated {calls} to {name}",
        };
        if (request.Operation != MethodEdit.ReplaceArgument && plan.Calls > 0)
        {
            action += $" and updated {calls}";
            if (plan.Replacements > 0)
            {
                action += $" including {WriteSummary.Count(plan.Replacements, "literal replacement")}";
            }
        }

        return action;
    }

    public static string DescribeWithRename(ChangeSignatureRequest request, SignaturePlan plan)
    {
        var parameter = request.Operation switch
        {
            MethodEdit.AddParameter => $"added parameter {request.AddedParameterName}",
            MethodEdit.RemoveParameter => $"removed {request.Parameter}",
            MethodEdit.RenameParameter => $"renamed {request.Parameter} to {request.Argument}",
            MethodEdit.Reorder => "reordered parameters",
            _ => string.Empty,
        };
        if (plan.Replacements == 0)
        {
            return $" and {parameter}";
        }

        var arguments = $"replaced {WriteSummary.Count(plan.Replacements, "argument")}";
        return parameter.Length == 0 ? $" and {arguments}" : $", {parameter} and {arguments}";
    }
}
