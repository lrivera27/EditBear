using EditBear.Writing;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Generation;

public class ServiceBuilder(GenerationRules rules)
{
    public string ClassText(string scope, string name, List<string> dependencies)
    {
        var members = Members(name, dependencies);
        return $"namespace {scope};\n\npublic class {name}\n{{\n{members}}}\n";
    }

    public SourceChange Register(ServiceRegistration registration, string types)
    {
        var tree = registration.Statement.SyntaxTree;
        var source = tree.GetText();
        var text = source.ToString();
        var position = registration.Statement.SpanStart;
        var line = source.Lines.GetLineFromPosition(position);
        var indent = text[line.Start..position];
        var newline = rules.Newline(text);
        var addition = $"{newline}{indent}{registration.Receiver}.{registration.Lifetime}<{types}>();";
        var updated = text.Insert(line.End, addition);
        return new SourceChange { Path = tree.FilePath, Original = text, Text = updated };
    }

    public SourceChange Inject(ClassDeclarationSyntax target, string contract)
    {
        var tree = target.SyntaxTree;
        var text = tree.ToString();
        var newline = rules.Newline(text);
        var members = Members(target.Identifier.ValueText, [contract]);
        var inserted = members.ReplaceLineEndings(newline);
        var position = target.OpenBraceToken.Span.End;
        var prefix = text[..position] + newline;
        var suffix = text[position..].TrimStart('\r', '\n');
        return new SourceChange { Path = tree.FilePath, Original = text, Text = prefix + inserted + suffix };
    }

    private string Members(string name, List<string> dependencies)
    {
        var fields = new List<string>();
        var parameters = new List<string>();
        var assignments = new List<string>();
        foreach (var dependency in dependencies)
        {
            var type = dependency.Split('.')[^1];
            var stem = type.Length > 1 && type[0] == 'I' && char.IsUpper(type[1]) ? type[1..] : type;
            var field = rules.ParameterName(stem);
            var parameter = rules.Escape(field);
            fields.Add($"    private readonly global::{dependency} _{field};");
            parameters.Add($"global::{dependency} {parameter}");
            assignments.Add($"        _{field} = {parameter};");
        }

        var constructor = $"    public {name}({string.Join(", ", parameters)})\n    {{\n{string.Join("\n", assignments)}\n    }}\n";
        return string.Join("\n", fields) + "\n\n" + constructor;
    }
}
