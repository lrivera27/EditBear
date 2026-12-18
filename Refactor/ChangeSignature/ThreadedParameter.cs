using EditBear.EditSource;
using EditBear.ResolveSymbol;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace EditBear.Refactor;

internal class ThreadedParameter(
    RefactorProject project,
    ForwardedArgument argument,
    string name,
    SourceChanges changes)
{
    private readonly SymbolResolver _resolver = new(project);
    private readonly Dictionary<ISymbol, SymbolResolution> _members = new(SymbolEqualityComparer.Default);
    private readonly OrderedDictionary<SymbolResolution, List<SymbolResolution>> _callees = [];
    private readonly HashSet<SymbolResolution> _supplied = [];
    private readonly SignaturePlan _plan = new();

    public SignaturePlan Plan(SymbolResolution entry)
    {
        var value = argument.Expression;
        changes.Add(value.SyntaxTree, value.Span, name);
        Register(entry);

        // Resolve each layer against the original snapshot before adding any parameters
        var layer = new List<SymbolResolution> { entry };
        while (layer.Count > 0)
        {
            var next = new List<SymbolResolution>();
            foreach (var target in layer)
            {
                _plan.Error = PlanFamily(target, next);
                if (_plan.Error.Length > 0)
                {
                    return _plan;
                }
            }

            _resolver.CollectReferences(next, includeNameOf: false);
            layer = next;
        }

        _plan.Error = CheckSources();
        var contracts = _callees.Keys.SelectMany(item => item.Interfaces).Distinct();
        _plan.InterfaceName = string.Join(", ", contracts);
        return _plan;
    }

    private void Register(SymbolResolution target)
    {
        _callees.Add(target, []);
        foreach (var member in target.Family)
        {
            _members.Add(member, target);
        }

        _plan.BindingNames.Add(target.Target.Name);
    }

    private string PlanFamily(SymbolResolution target, List<SymbolResolution> next)
    {
        if (target.Incomplete.Length > 0)
        {
            return target.Incomplete;
        }

        if (target.RenameRestriction.Length > 0)
        {
            return target.RenameRestriction;
        }

        foreach (var declaration in target.Declarations.Keys)
        {
            if (declaration.Parent is not MethodDeclarationSyntax method)
            {
                return "Choose ordinary C# methods for parameter forwarding.";
            }

            var error = AddParameter(method);
            if (error.Length > 0)
            {
                return error;
            }

            _plan.Declarations++;
        }

        foreach (var reference in target.References)
        {
            var error = Forward(reference, target, next);
            if (error.Length > 0)
            {
                return error;
            }
        }

        return string.Empty;
    }

    private string AddParameter(MethodDeclarationSyntax method)
    {
        var model = project.Snapshot.GetSemanticModel(method.SyntaxTree);
        var declared = model.GetDeclaredSymbol(method);
        if (declared is not { MethodKind: MethodKind.Ordinary, IsExtensionMethod: false, IsVararg: false }
            || CSharpMethod.IsImplicitName(declared.Name))
        {
            return $"Review method '{method.Identifier}' before forwarding a parameter.";
        }

        if (declared.Parameters.Any(IsSource))
        {
            return $"'{declared}' already takes a parameter of type '{argument.Type}'.";
        }

        var typeName = argument.Type.ToMinimalDisplayString(model, method.ParameterList.SpanStart);
        var addition = new ChangeSignatureRequest
        {
            Operation = MethodEdit.AddParameter,
            Parameter = $"{typeName} {name}",
            AddedParameterName = name,
        };
        return SignatureEdits.ApplyToDeclaration(addition, method, changes, model);
    }

    private bool IsSource(IParameterSymbol parameter)
    {
        if (!SymbolEqualityComparer.Default.Equals(parameter.Type, argument.Type))
        {
            return false;
        }

        // Do not use an unrelated scalar such as an order ID as a page size
        return argument.Type.SpecialType == SpecialType.None || parameter.Name == name;
    }

    private string Forward(SyntaxToken reference, SymbolResolution target, List<SymbolResolution> next)
    {
        var expression = SignatureEdits.ReferenceExpression(reference);
        if (expression == null)
        {
            return "Review an unresolved method reference.";
        }

        var model = project.Snapshot.GetSemanticModel(expression.SyntaxTree);
        if (expression.Parent is not InvocationExpressionSyntax call || call.Expression != expression)
        {
            var inNameOf = expression.Ancestors().OfType<InvocationExpressionSyntax>()
                .Any(node => model.GetOperation(node) is INameOfOperation);
            return inNameOf ? string.Empty : $"Review a method group for '{target.Target.Name}'.";
        }

        if (model.GetEnclosingSymbol(call.SpanStart) is not IMethodSymbol { MethodKind: MethodKind.Ordinary } caller
            || call.Ancestors().Any(node => node is QueryExpressionSyntax or AttributeSyntax))
        {
            return $"Choose calls from ordinary methods to forward '{name}' into '{target.Target.Name}'.";
        }

        var sources = caller.Parameters.Where(IsSource).ToList();
        if (sources.Count == 0)
        {
            var upstream = ResolveCaller(caller, next);
            _callees[upstream].Add(target);
            SignatureEdits.AppendArgument(changes, call, name, name);
            _plan.Calls++;
            return string.Empty;
        }

        if (sources is not [{ RefKind: RefKind.None } source]
            || source.NullableAnnotation == NullableAnnotation.Annotated
            || source.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() is not ParameterSyntax parameter)
        {
            return $"Choose one ordinary '{argument.Type}' parameter on '{caller}'.";
        }

        var visible = model.LookupSymbols(call.SpanStart, name: source.Name);
        if (visible is not [var local] || !SymbolEqualityComparer.Default.Equals(local, source))
        {
            return $"Review shadowed parameter '{source.Name}' in '{caller}'.";
        }

        _plan.ParameterSources.Add($"{caller}.{parameter.Identifier.Text}");
        _supplied.Add(target);
        SignatureEdits.AppendArgument(changes, call, name, parameter.Identifier.Text);
        _plan.Calls++;
        return string.Empty;
    }

    private SymbolResolution ResolveCaller(IMethodSymbol caller, List<SymbolResolution> next)
    {
        var definition = MemberFamily.Definition(caller);
        if (_members.TryGetValue(definition, out var existing))
        {
            return existing;
        }

        var target = _resolver.ResolveMember(definition);
        Register(target);
        next.Add(target);
        return target;
    }

    private string CheckSources()
    {
        // Reject a disconnected root or recursive cycle with no real source of the value
        var pending = new Queue<SymbolResolution>(_supplied);
        while (pending.TryDequeue(out var caller))
        {
            foreach (var callee in _callees[caller])
            {
                if (_supplied.Add(callee))
                {
                    pending.Enqueue(callee);
                }
            }
        }

        var missing = _callees.Keys.LastOrDefault(target => !_supplied.Contains(target));
        return missing == null
            ? string.Empty
            : $"No caller supplies '{argument.Type}' to '{missing.Target}'. Pass it at an entry point first.";
    }
}
