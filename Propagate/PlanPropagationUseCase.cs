using EditBear.EditSource;
using EditBear.FileEdits;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Propagate;

internal class PlanPropagationUseCase
{
    public List<PlannedSourceEdit> Execute(string property, string model, string dto, List<string> mappings)
    {
        var declaration = property.Split('=', 2)[0];
        if (declaration.Split(' ', StringSplitOptions.RemoveEmptyEntries) is not [var type, var name]
            || !PropertyTypes.VisualBasicTypes.ContainsKey(type) || !SyntaxFacts.IsValidIdentifier(name))
        {
            return [new PlannedSourceEdit { Error = "Supply one primitive property such as 'string Title'." }];
        }

        if (mappings.Count == 0 || mappings.Append(model).Append(dto).Any(path => !path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)))
        {
            return [new PlannedSourceEdit { Error = "Supply two C# classes and at least one C# mapping file." }];
        }

        var first = AddProperty(model, property);
        if (first.Error.Length > 0)
        {
            return [first];
        }

        var second = AddProperty(dto, property);
        if (second.Error.Length > 0)
        {
            return [second];
        }

        var source = ReadClass(first);
        var target = ReadClass(second);
        if (source == null || target == null || source.Identifier.ValueText == target.Identifier.ValueText
            || PropertyProjection.NamespaceOf(source) != PropertyProjection.NamespaceOf(target))
        {
            return [new PlannedSourceEdit { Error = "Choose distinct non-generic classes in the same namespace without inheritance." }];
        }

        var projection = new PropertyProjection(source.Identifier.Text, target.Identifier.Text, PropertyProjection.NamespaceOf(source), name);
        var plans = new List<PlannedSourceEdit> { first, second };
        var planner = new PlanSourceEditUseCase();
        plans.AddRange(mappings.Select(path => planner.Execute(path, projection.Add)));
        return plans;
    }

    private static PlannedSourceEdit AddProperty(string path, string property)
    {
        return new PlanSourceChangesUseCase().Execute(new EditSourceRequest
        {
            SourcePath = path,
            Changes = [new SourceChange { Operation = EditOperation.Properties, Properties = [property] }],
        });
    }

    private static ClassDeclarationSyntax? ReadClass(PlannedSourceEdit plan)
    {
        var root = CSharpSyntaxTree.ParseText(plan.Content.RemainingSource).GetCompilationUnitRoot();
        var members = root.Members is [BaseNamespaceDeclarationSyntax scope] ? scope.Members : root.Members;
        return members is [ClassDeclarationSyntax { TypeParameterList: null, BaseList: null } model] ? model : null;
    }
}
