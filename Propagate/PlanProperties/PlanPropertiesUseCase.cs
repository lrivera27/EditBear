using EditBear.EditSource;
using EditBear.FileEdits;
using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.Propagate;

internal class PlanPropertiesUseCase(PlanSourceChangesUseCase planChanges)
{
    public PropertyPlan Execute(PropagateRequest request)
    {
        var name = ReadPropertyName(request.Property);
        if (name.Length == 0)
        {
            return new PropertyPlan { Error = "Supply one primitive property such as 'string Title'." };
        }

        if (!HasCSharpTargets(request))
        {
            return new PropertyPlan { Error = "Supply two C# classes and at least one C# mapping file." };
        }

        var model = AddProperty(request.Model, request.Property);
        if (model.Error.Length > 0)
        {
            return new PropertyPlan { Error = model.Error };
        }

        var dto = AddProperty(request.Dto, request.Property);
        if (dto.Error.Length > 0)
        {
            return new PropertyPlan { Error = dto.Error };
        }

        return new PropertyPlan { Name = name, Model = model, Dto = dto };
    }

    private static string ReadPropertyName(string property)
    {
        var declaration = property.Split('=', 2)[0];
        if (declaration.Split(' ', StringSplitOptions.RemoveEmptyEntries) is not [var type, var name]
            || !PropertyTypes.VisualBasicTypes.ContainsKey(type) || !SyntaxFacts.IsValidIdentifier(name))
        {
            return string.Empty;
        }

        return name;
    }

    private static bool HasCSharpTargets(PropagateRequest request)
    {
        return request.Mappings.Count > 0 && request.Mappings.Append(request.Model).Append(request.Dto)
            .All(path => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase));
    }

    private PlannedSourceEdit AddProperty(string path, string property)
    {
        var change = new SourceChange { Operation = EditOperation.Properties, Properties = [property] };
        var request = new EditSourceRequest { SourcePath = path, Changes = [change] };
        return planChanges.Execute(request);
    }
}
