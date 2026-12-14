using System.Text.RegularExpressions;
using EditBear.FileEdits;
using Microsoft.CodeAnalysis.VisualBasic.Syntax;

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
        if (!Regex.IsMatch(name, @"\A" + Name + @"\z") || VisualBasicSyntax.IsReserved(name)
            || Regex.IsMatch(source, $@"\b{name}\b", IgnoreCase))
        {
            return new SourceEditContent { Error = Unsupported };
        }

        var lookup = VisualBasicMethod.Find(source, change.Scope);
        if (lookup.Node is not MethodBlockSyntax method)
        {
            return new SourceEditContent { Error = lookup.Error.Length > 0 ? lookup.Error : Unsupported };
        }

        var lines = method.ToString().ReplaceLineEndings("\n").Split('\n').ToList();
        var signature = Regex.Match(lines[0], @"^(?:(?:Public|Private|Friend|Protected|Shared|Overloads)\s+)*Function\s+" +
            Name + @"\((" + Parameter + @"(?:\s*,\s*" + Parameter + @")*)\)\s+As\s+(" + Number + @")\s*$", IgnoreCase);
        if (!signature.Success)
        {
            return new SourceEditContent { Error = Unsupported };
        }

        var parameters = signature.Groups[1].Value;
        var arguments = Regex.Matches(parameters, Name + @"(?=\s+As\s+)", IgnoreCase).Select(match => match.Value).ToList();
        var body = lines[1..^1];
        var locals = ReadCalculationLocals(body, arguments);
        if (locals == null)
        {
            return new SourceEditContent { Error = Unsupported };
        }

        if (change.Operation == EditOperation.Rename)
        {
            return RenameLocal(source, change, locals);
        }

        if (Regex.IsMatch(source, @"\b(Inherits|Implements)\b", IgnoreCase))
        {
            return new SourceEditContent { Error = Unsupported };
        }

        var modifier = method.Parent is ModuleBlockSyntax ? string.Empty : "Shared ";
        var call = $"Return {name}({string.Join(", ", arguments)})";
        var indentedBody = body.Select(line => "    " + line.TrimStart());
        var statements = string.Join(newline, indentedBody);
        var helper = $"Private {modifier}Function {name}({parameters}) As {signature.Groups[2].Value}{newline}{statements}{newline}End Function";
        var updated = VisualBasicSource.Add(source, helper, newline);
        if (updated.Error.Length > 0)
        {
            return updated;
        }

        return VisualBasicSource.ReplaceBody(updated.RemainingSource, change.Scope, call, newline);
    }

    private static SourceEditContent RenameLocal(string source, SourceChange change, List<string> locals)
    {
        if (!locals.Contains(change.Find, StringComparer.OrdinalIgnoreCase))
        {
            return new SourceEditContent { Error = Unsupported };
        }

        // Skip comments and preserve the original line endings
        var pattern = @"'[^\r\n\u0085\u2028\u2029]*|\b" + Regex.Escape(change.Find) + @"\b";
        var body = new MethodBody(isVisualBasic: true);
        return body.Edit(source, change.Scope, (code, _, _) => new SourceEditContent
        {
            RemainingSource = Regex.Replace(code, pattern, match => match.Value.StartsWith('\'') ? match.Value : change.Text, IgnoreCase),
        });
    }

    private static List<string>? ReadCalculationLocals(List<string> body, List<string> arguments)
    {
        var locals = new List<string>();
        var names = new List<string>(arguments);
        var statements = body.Select(line => line.Split('\'', 2)[0].Trim()).Where(code => code.Length > 0).ToList();
        if (statements.Count == 0)
        {
            return null;
        }

        foreach (var code in statements.SkipLast(1))
        {
            var local = Regex.Match(code, @"^Dim\s+(" + Name + @")(?:\s+As\s+" + Number + @")?\s*=\s*(.+)$", IgnoreCase);
            var name = local.Groups[1].Value;
            if (!local.Success || VisualBasicSyntax.IsReserved(name) || names.Contains(name, StringComparer.OrdinalIgnoreCase)
                || !IsCalculation(local.Groups[2].Value, names))
            {
                return null;
            }

            names.Add(name);
            locals.Add(name);
        }

        var result = Regex.Match(statements[^1], @"^Return\s+(.+)$", IgnoreCase);
        return result.Success && IsCalculation(result.Groups[1].Value, names) ? locals : null;
    }

    private static bool IsCalculation(string expression, List<string> names)
    {
        // Exclude strings, calls, inferred names and member access
        return Regex.IsMatch(expression, @"\A[ A-Za-z0-9_+*/()-]+\z")
            && !Regex.IsMatch(expression, @"\w\s*\(")
            && Regex.Matches(expression, Name).All(match => names.Contains(match.Value, StringComparer.OrdinalIgnoreCase));
    }
}
