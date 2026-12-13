using System.Text.RegularExpressions;
using EditBear.FileEdits;

namespace EditBear.EditSource;

internal static class VisualBasicRefactor
{
    private const RegexOptions IgnoreCase = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private const string Name = @"[A-Za-z][A-Za-z0-9_]*";
    private const string Number = @"(?:Integer|Long|Decimal|Double)";
    private const string Parameter = Name + @"\s+As\s+" + Number;
    private const string Unsupported = "Choose a simple numeric VB function and an unused identifier.";

    internal static SourceEditContent Execute(string source, SourceChange change, string newline)
    {
        var name = change.Text;
        if (!Regex.IsMatch(name, @"\A" + Name + @"\z") || VisualBasicSource.IsReserved(name)
            || Regex.IsMatch(source, $@"\b{name}\b", IgnoreCase))
        {
            return new SourceEditContent { Error = Unsupported };
        }

        var inspection = VisualBasicSource.Inspect(source, change.Scope);
        if (inspection.Error.Length > 0)
        {
            return inspection;
        }

        var lines = inspection.RemainingSource.ReplaceLineEndings("\n").Split('\n').ToList();
        var signature = Regex.Match(lines[0], @"^(?:(?:Public|Private|Friend|Protected|Shared|Overloads)\s+)*Function\s+" +
            Name + @"\((" + Parameter + @"(?:\s*,\s*" + Parameter + @")*)\)\s+As\s+(" + Number + @")\s*$", IgnoreCase);
        if (!signature.Success)
        {
            return new SourceEditContent { Error = Unsupported };
        }

        var parameters = signature.Groups[1].Value;
        var arguments = Regex.Matches(parameters, Name + @"(?=\s+As\s+)", IgnoreCase).Select(match => match.Value).ToList();
        if (change.Operation == EditOperation.Rename)
        {
            var local = Regex.Match(lines[1], @"^\s*Dim\s+(" + Name + @")(?:\s+As\s+" + Number + @")?\s*=\s*(.+)$", IgnoreCase);
            if (lines.Count != 4 || !local.Success || VisualBasicSource.IsReserved(change.Find) || !local.Groups[1].Value.Equals(change.Find, StringComparison.OrdinalIgnoreCase)
                || arguments.Contains(change.Find, StringComparer.OrdinalIgnoreCase) || !IsCalculation(local.Groups[2].Value, arguments))
            {
                return new SourceEditContent { Error = Unsupported };
            }

            arguments.Add(change.Find);
        }
        else if (lines.Count != 3 || Regex.IsMatch(source, @"\b(Module|Inherits|Implements)\b", IgnoreCase))
        {
            return new SourceEditContent { Error = Unsupported };
        }

        var result = Regex.Match(lines[^2], @"^\s*Return\s+(.+)$", IgnoreCase);
        var expression = result.Groups[1].Value;
        if (!result.Success || !IsCalculation(expression, arguments))
        {
            return new SourceEditContent { Error = Unsupported };
        }

        if (change.Operation == EditOperation.Rename)
        {
            return VisualBasicSource.Scope(source, change.Scope, body => new SourceEditContent
            {
                RemainingSource = Regex.Replace(body, $@"\b{change.Find}\b", name, IgnoreCase),
            });
        }

        var call = $"Return {name}({string.Join(", ", arguments)})";
        var helper = $"Private Shared Function {name}({parameters}) As {signature.Groups[2].Value}{newline}    Return {expression}{newline}End Function";
        var updated = VisualBasicSource.Add(source, helper, newline);
        if (updated.Error.Length > 0)
        {
            return updated;
        }

        return VisualBasicSource.ReplaceBody(updated.RemainingSource, change.Scope, call, newline);
    }

    private static bool IsCalculation(string expression, List<string> names)
    {
        // Exclude strings, calls, inferred names and member access
        return Regex.IsMatch(expression, @"\A[ A-Za-z0-9_+*/()-]+\z")
            && !Regex.IsMatch(expression, @"\w\s*\(")
            && Regex.Matches(expression, Name).All(match => names.Contains(match.Value, StringComparer.OrdinalIgnoreCase));
    }
}
