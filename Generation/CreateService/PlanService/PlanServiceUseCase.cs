using EditBear.Writing;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Generation;

public class PlanServiceUseCase(GenerationRules rules) : IUseCase<PlanServiceRequest, GenerationPlan>
{
    public Result<GenerationPlan> Execute(PlanServiceRequest request)
    {
        var destination = request.Destination;
        var service = request.Service;

        // Build the registration and its sources in write order
        var changes = service is { Contract: { } contract, Consumer: { } consumer }
            ? InterfaceChanges(destination, service.Example, contract, consumer)
            : ConcreteChanges(destination, service.Example, service.Dependencies);
        var plan = new GenerationPlan { ServiceName = destination.Name, Changes = changes };

        return new Result<GenerationPlan>.Success(plan);
    }

    private List<SourceChange> InterfaceChanges(
        ServiceDestination destination,
        ServiceRegistration example,
        string contract,
        ClassDeclarationSyntax consumer)
    {
        var scope = destination.Namespace;
        var name = destination.Name;
        var registration = Register(example, $"global::{scope}.{contract}, global::{scope}.{name}");
        var directory = Path.GetDirectoryName(destination.Path) ?? "";
        var interfacePath = Path.Combine(directory, contract + ".cs");
        var declaration = NewSource(registration, interfacePath, $"namespace {scope};\n\npublic interface {contract}\n{{\n}}\n");
        var implementation = NewSource(registration, destination.Path, $"namespace {scope};\n\npublic class {name} : {contract}\n{{\n}}\n");
        var injection = Inject(consumer, $"{scope}.{contract}");

        return [registration, declaration, implementation, injection];
    }

    private List<SourceChange> ConcreteChanges(
        ServiceDestination destination,
        ServiceRegistration example,
        List<string> dependencies)
    {
        var scope = destination.Namespace;
        var name = destination.Name;
        var registration = Register(example, $"global::{scope}.{name}");
        var members = Members(name, dependencies);
        var text = $"namespace {scope};\n\npublic class {name}\n{{\n{members}}}\n";
        var implementation = NewSource(registration, destination.Path, text);

        return [registration, implementation];
    }

    private SourceChange NewSource(SourceChange registration, string path, string text)
    {
        var newline = rules.Newline(registration.Text);
        var source = text.ReplaceLineEndings(newline);

        return new SourceChange { Path = path, Text = source, EncodingSource = registration.Path };
    }

    private SourceChange Register(ServiceRegistration registration, string types)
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

    private SourceChange Inject(ClassDeclarationSyntax target, string contract)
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
