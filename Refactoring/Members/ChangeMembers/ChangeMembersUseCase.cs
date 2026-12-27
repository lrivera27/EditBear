using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.Refactoring;

public class ChangeMembersUseCase(MemberRelations relations) : IUseCase<MemberChangeRequest, ChangeMembersResult>
{
    public Result<ChangeMembersResult> Execute(MemberChangeRequest request)
    {
        // Keep the selection count and the exact method signature for a single rename
        var members = request.Selection.Members;
        var changes = new ChangeMembersResult
        {
            MemberCount = members.Count,
            RenamedMethod = request.Options.Verb == "rename" && members is [IMethodSymbol method] ? method : null
        };

        ILookup<string, SimpleNameSyntax>? index = null;

        // Finish each member before inspecting the next so the first error wins
        foreach (var member in members)
        {
            // Check the destination and every related contract
            var target = Target(request, member);
            var error = Validate(target);

            if (error != null)
                return new Result<ChangeMembersResult>.Failure($"{member}: {error}");

            // Rewrite related declarations and parameter references
            var declared = PlanDeclarations(target);

            if (declared is not Result<DeclarationChanges>.Success { Value: var definitions })
                return Failure(member, declared);

            // Share one syntax walk after the first declaration passes validation
            index ??= IndexNames(request);
            var names = index?[member.Name] ?? relations.Names(target.Project, member.Name, target.Destination);

            // Match bound callers and retain the names that must be checked after editing
            var used = PlanUses(target, names);

            if (used is not Result<UsageChanges>.Success { Value: var references })
                return Failure(member, used);

            // Combine only complete plans in declaration and usage order
            changes.Edits.AddRange(definitions.Edits);
            changes.Edits.AddRange(references.Edits);
            changes.Checks.AddRange(references.Checks);
            changes.Interfaces.AddRange(definitions.Interfaces);
            changes.Declarations += definitions.Count;
            changes.Calls += references.Calls;
            changes.Other += references.Other;
            changes.Replacements += references.Replacements;
        }

        return new Result<ChangeMembersResult>.Success(changes);
    }

    private ILookup<string, SimpleNameSyntax>? IndexNames(MemberChangeRequest request)
    {
        var selection = request.Selection;

        if (selection.Members.Count <= 1)
            return null;

        var options = request.Options;
        var owners = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var member in selection.Members)
        {
            if (!owners.TryAdd(member.Name, member.Name))
                return null;

            var destination = Destination(options.Selector.Pattern, options.Rename, member.Name);

            // Overlapping names need separate walks to preserve the first conflicting member
            if (destination != null && !owners.TryAdd(destination, member.Name))
                return null;
        }

        var names = relations.Names(selection.Project);

        return names
            .Where(name => owners.ContainsKey(name.Identifier.ValueText))
            .ToLookup(name => owners[name.Identifier.ValueText], StringComparer.Ordinal);
    }

    private MemberTarget Target(MemberChangeRequest request, ISymbol member)
    {
        var selection = request.Selection;

        return new MemberTarget
        {
            Project = selection.Project,
            Options = request.Options,
            Member = member,
            Family = relations.Family(selection.Project, member),
            Destination = Destination(request.Options.Selector.Pattern, request.Options.Rename, member.Name)
        };
    }

    private string? Destination(string pattern, string? rename, string name)
    {
        var index = pattern.IndexOf('*');

        if (index < 0)
            return rename;

        var length = name.Length - pattern.Length + 1;
        var capture = name.Substring(index, length);

        return rename?.Replace("*", capture);
    }

    private string? Validate(MemberTarget target)
    {
        var project = target.Project;
        var member = target.Member;

        if (project.PossibleVisualBasicUse(member.Name))
            return "A possible VB reference requires review.";

        var contractError = ValidateContracts(target);

        if (contractError != null)
            return contractError;

        var implicitMethod = member.Name is "GetEnumerator" or "Equals" or "Dispose" or "GetAwaiter" or "MoveNext";

        if (implicitMethod && !IsEnumMember(member))
            return "Implicit method use requires review.";

        var destinationError = ValidateDestination(target);

        if (destinationError != null)
            return destinationError;

        return member is IMethodSymbol method ? ValidateParameters(target, method) : null;
    }

    private bool IsEnumMember(ISymbol member) => member is IFieldSymbol { ContainingType.TypeKind: TypeKind.Enum };

    private string? ValidateContracts(MemberTarget target)
    {
        var unsafeDeclaration = target.Project.Compilations
            .SelectMany(compilation => compilation.GetDeclarationDiagnostics())
            .FirstOrDefault(d =>
                d.Severity == DiagnosticSeverity.Error && d.Id is "CS0101" or "CS0260" or "CS0263" or "CS0262");

        if (unsafeDeclaration != null)
            return unsafeDeclaration.ToString();

        // Enum constants cannot participate in an override or interface contract
        if (IsEnumMember(target.Member))
            return null;

        var unresolved = target.Project
            .Types()
            .Any(type =>
                type.BaseType?.TypeKind == TypeKind.Error || type.Interfaces.Any(i => i.TypeKind == TypeKind.Error));

        if (unresolved)
            return "An unresolved base class or interface prevents contract discovery.";

        var name = target.Member.Name;
        var external = target.Family.Any(symbol =>
        {
            if (symbol.DeclaringSyntaxReferences.Length == 0)
                return true;

            return symbol.Name != name && !symbol.Name.EndsWith("." + name, StringComparison.Ordinal);
        });

        return external ? "Unsupported external contract." : null;
    }

    private string? ValidateDestination(MemberTarget target)
    {
        if (target.Destination is not { } destination)
            return null;

        var implicitMember = destination is "Dispose" or "GetEnumerator";
        var accessor = destination.StartsWith("get_") || destination.StartsWith("set_");

        var reserved = implicitMember || accessor;

        if (reserved && !IsEnumMember(target.Member))
            return "Choose a valid new identifier.";

        if (!target.Project.Identifier(destination))
            return "Choose a valid new identifier.";

        var conflict = target.Family.Any(symbol =>
        {
            var owner = symbol.ContainingType;

            return owner?.Name == destination || owner
                ?.GetMembers(destination)
                .Any() == true || symbol.Name == destination;
        });

        return conflict ? "Conflict with an existing identifier." : null;
    }

    private string? ValidateParameters(MemberTarget target, IMethodSymbol method)
    {
        var options = target.Options;

        if (options.Verb != "rename" && target.Family
            .OfType<IMethodSymbol>()
            .Any(UnsupportedSignature))
            return "Unsupported optional or indirect parameter.";

        if (options.Position >= method.Parameters.Length)
            return "Choose a one-based argument position.";

        if (options.Position is int position && !Replacement(options, method.Parameters[position]))
            return "Choose distinct literals matching the parameter type.";

        if (options.Operation == "--add")
        {
            var parts = options.Value.Split(' ');
            var valid = parts.Length == 2 && target.Project.Identifier(parts[1]) && Literal(parts[0], options.Argument);

            return valid ? null : "Expected a parameter and matching literal.";
        }

        if (options.Operation == "--reorder")
        {
            var names = options.Value
                .Split(',')
                .Order();
            var existing = method.Parameters
                .Select(p => p.Name)
                .Order();

            return names.SequenceEqual(existing) ? null : "Supply all parameter names.";
        }

        if (options.Operation is not ("--remove" or "--rename"))
            return null;

        var parameter = method.Parameters.FirstOrDefault(p => p.Name == options.Value);

        if (parameter == null || options.Operation == "--rename" && !target.Project.Identifier(options.Argument))
            return "Invalid parameter.";

        return options.Operation == "--remove" && parameter.Ordinal == options.Position ? "Cannot replace removed parameter." : null;
    }

    private bool UnsupportedSignature(IMethodSymbol method)
    {
        if (method.IsVararg || method.IsExtensionMethod)
            return true;

        return method.Parameters.Any(p => p.IsOptional || p.IsParams || p.RefKind != RefKind.None);
    }

    private bool Replacement(MemberArguments request, IParameterSymbol parameter)
    {
        var type = parameter.Type.ToDisplayString();

        return request.From != request.To && Literal(type, request.From) && Literal(type, request.To);
    }

    private bool Literal(string type, string text)
    {
        var expression = SyntaxFactory.ParseExpression(text);

        if (expression.ContainsDiagnostics || expression.ToString() != text)
            return false;

        return expression is LiteralExpressionSyntax literal && literal.Token.Value switch
        {
            int => type == "int",
            string => type == "string",
            bool => type == "bool",
            _ => false
        };
    }

    private Result<DeclarationChanges> PlanDeclarations(MemberTarget target)
    {
        var changes = new DeclarationChanges
        {
            Interfaces = target.Family
                .Select(symbol => symbol.ContainingType)
                .OfType<INamedTypeSymbol>()
                .Where(type => type.TypeKind == TypeKind.Interface)
                .ToList()
        };

        if (target.Options.Operation == null && target.Destination == null)
            return new Result<DeclarationChanges>.Success(changes);

        foreach (var reference in target.Family.SelectMany(Declarations))
        {
            var node = reference.GetSyntax();
            var identifier = Identifier(node);

            if (identifier == default)
                return new Result<DeclarationChanges>.Failure("Unsupported declaration.");

            changes.Count++;

            if (target.Destination != null)
            {
                var rename = RefactoringEdit.Replace(node.SyntaxTree, identifier.Span, target.Destination);
                changes.Edits.Add(rename);
            }

            if (node is TypeDeclarationSyntax type && target.Destination != null)
            {
                var constructors = RenameConstructors(type, target.Destination);
                changes.Edits.AddRange(constructors);
                changes.Count += constructors.Count;
            }

            if (node is not MethodDeclarationSyntax method || target.Member is not IMethodSymbol selected)
                continue;

            if (target.Options.Operation == null)
                continue;

            var parameters = RewriteParameters(method, selected, target.Options, target.Project);

            if (parameters is not Result<List<RefactoringEdit>>.Success { Value: var edits })
                return parameters.PropagateFailure<DeclarationChanges>();

            changes.Edits.AddRange(edits);
        }

        return new Result<DeclarationChanges>.Success(changes);
    }

    private IEnumerable<SyntaxReference> Declarations(ISymbol symbol)
    {
        var implementation = symbol switch
        {
            IMethodSymbol { PartialImplementationPart: { } method } => method.DeclaringSyntaxReferences,
            IPropertySymbol { PartialImplementationPart: { } property } => property.DeclaringSyntaxReferences,
            _ => []
        };

        return symbol.DeclaringSyntaxReferences.Concat(implementation);
    }

    private SyntaxToken Identifier(SyntaxNode node)
    {
        return node switch
        {
            MethodDeclarationSyntax method => method.Identifier,
            BaseTypeDeclarationSyntax type => type.Identifier,
            PropertyDeclarationSyntax property => property.Identifier,
            EnumMemberDeclarationSyntax member => member.Identifier,
            VariableDeclaratorSyntax variable => variable.Identifier,
            _ => default
        };
    }

    private List<RefactoringEdit> RenameConstructors(TypeDeclarationSyntax type, string destination)
    {
        var constructors = type.Members
            .OfType<ConstructorDeclarationSyntax>()
            .Select(c => c.Identifier);
        var destructors = type.Members
            .OfType<DestructorDeclarationSyntax>()
            .Select(d => d.Identifier);

        return constructors
            .Concat(destructors)
            .Select(token => RefactoringEdit.Replace(type.SyntaxTree, token.Span, destination))
            .ToList();
    }

    private Result<List<RefactoringEdit>> RewriteParameters(
        MethodDeclarationSyntax method,
        IMethodSymbol selected,
        MemberArguments options,
        RefactoringProject project)
    {
        var newName = options.Operation switch
        {
            "--add" => options.Value.Split(' ')[1],
            "--rename" => options.Argument,
            _ => null
        };

        if (newName != null && method
            .DescendantTokens()
            .Any(t => t.ValueText == newName))
            return new Result<List<RefactoringEdit>>.Failure("Conflict with existing identifier.");

        if (options.Operation == "--add")
        {
            var prefix = method.ParameterList.Parameters.Count > 0 ? ", " : "";
            var edit = RefactoringEdit.Insert(method, method.ParameterList.CloseParenToken.SpanStart, prefix + options.Value);

            return new Result<List<RefactoringEdit>>.Success([edit]);
        }

        if (options.Operation == "--reorder")
            return Reorder(method, selected, options.Value);

        var ordinal = selected.Parameters.Single(p => p.Name == options.Value).Ordinal;
        var model = project.Model(method.SyntaxTree);

        return ChangeParameter(method, model, ordinal, options);
    }

    private Result<List<RefactoringEdit>> Reorder(MethodDeclarationSyntax method, IMethodSymbol selected, string order)
    {
        var parameters = method.ParameterList.Parameters;
        var comments = method.ParameterList
            .DescendantTrivia()
            .Any(trivia =>
                trivia.IsKind(SyntaxKind.MultiLineCommentTrivia) || trivia.IsKind(SyntaxKind.SingleLineCommentTrivia));

        if (parameters.Count == 0 || comments)
            return new Result<List<RefactoringEdit>>.Failure("Choose a nonempty parameter list without embedded comments.");

        var reordered = order
            .Split(',')
            .Select(name => parameters[selected.Parameters.Single(p => p.Name == name).Ordinal]);
        var span = TextSpan.FromBounds(parameters.First().SpanStart, parameters.Last().Span.End);
        var edit = RefactoringEdit.Replace(method.SyntaxTree, span, string.Join(", ", reordered));

        return new Result<List<RefactoringEdit>>.Success([edit]);
    }

    private Result<List<RefactoringEdit>> ChangeParameter(
        MethodDeclarationSyntax method,
        SemanticModel model,
        int ordinal,
        MemberArguments options)
    {
        var parameters = method.ParameterList.Parameters;
        var target = model.GetDeclaredSymbol(parameters[ordinal]);
        var edits = new List<RefactoringEdit>();

        foreach (var name in method
            .DescendantNodes()
            .OfType<IdentifierNameSyntax>())
        {
            if (name.Parent is NameColonSyntax || model.GetSymbolInfo(name).Symbol is not IParameterSymbol symbol)
                continue;

            if (!SymbolEqualityComparer.Default.Equals(symbol, target))
                continue;

            if (options.Operation == "--remove")
                return new Result<List<RefactoringEdit>>.Failure("Cannot remove a used parameter.");

            var rename = RefactoringEdit.Replace(name, options.Argument);
            edits.Add(rename);
        }

        var declaration = options.Operation == "--remove"
            ? RemoveItem(parameters, ordinal)
            : RefactoringEdit.Replace(method.SyntaxTree, parameters[ordinal].Identifier.Span, options.Argument);
        edits.Add(declaration);

        return new Result<List<RefactoringEdit>>.Success(edits);
    }

    private RefactoringEdit RemoveItem<T>(SeparatedSyntaxList<T> list, int index) where T : SyntaxNode
    {
        var start = index == 0 ? list[0].SpanStart : list[index - 1].Span.End;
        var end = index == 0 && list.Count > 1 ? list[1].SpanStart : list[index].Span.End;
        var span = TextSpan.FromBounds(start, end);

        return RefactoringEdit.Replace(list[index].SyntaxTree, span, "");
    }

    private Result<UsageChanges> PlanUses(MemberTarget target, IEnumerable<SimpleNameSyntax> names)
    {
        var changes = new UsageChanges();

        foreach (var name in names)
        {
            var model = target.Project.Model(name.SyntaxTree);

            if (target.Member is INamedTypeSymbol && IsAlias(name, model))
                continue;

            var symbol = Resolve(model, name, target.Member);

            if (symbol == null && UnrelatedGroup(model, name, target.Family))
                continue;

            if (symbol == null && name.Identifier.ValueText == target.Member.Name)
                return new Result<UsageChanges>.Failure($"unresolved use of {target.Member.Name}.");

            if (symbol == null)
                continue;

            // A rename may also redirect an existing use of the destination name
            if (target.Destination != null || symbol is IMethodSymbol)
                changes.Checks.Add(new BindingCheck { Name = name, Symbol = symbol });

            if (!target.Family.Contains(symbol))
                continue;

            if (IsEnumMember(target.Member) && IncompleteLookup(model, name))
                return new Result<UsageChanges>.Failure("An unresolved base class could hide this enum use. Include its declaration under --root.");

            if (target.Destination != null && InferredProjection(name))
                return new Result<UsageChanges>.Failure("Choose explicit names before renaming inferred projections.");

            if (target.Destination != null)
            {
                var rename = RefactoringEdit.Replace(name.SyntaxTree, name.Identifier.Span, target.Destination);
                changes.Edits.Add(rename);
            }

            var call = relations.Call(name);

            if (call == null && target.Options.Verb != "rename" && !InNameOf(name))
                return new Result<UsageChanges>.Failure("Unsupported method group.");

            if (call == null || target.Member is not IMethodSymbol selected || symbol is not IMethodSymbol bound)
            {
                changes.Other++;

                continue;
            }

            // The identifier edit already covers a plain rename
            if (target.Options.Verb == "rename")
            {
                changes.Calls++;

                continue;
            }

            var planned = RewriteArguments(call, selected, bound, target.Options, model);

            if (planned is not Result<ArgumentChanges>.Success { Value: var result })
                return planned.PropagateFailure<UsageChanges>();

            changes.Edits.AddRange(result.Edits);
            changes.Replacements += result.Replacements;

            if (target.Options.Operation != null || target.Destination != null || result.Replacements > 0)
                changes.Calls++;
        }

        if (target.Options.Position != null && changes.Replacements == 0)
            return new Result<UsageChanges>.Failure("No call sites matched.");

        return new Result<UsageChanges>.Success(changes);
    }

    private bool IncompleteLookup(SemanticModel model, SimpleNameSyntax name)
    {
        // A missing base can supply the type name itself, even in a qualified access
        if (name.Parent is MemberAccessExpressionSyntax access && GloballyQualified(access))
            return false;

        var scope = model.GetEnclosingSymbol(name.SpanStart);
        var enclosing = scope as INamedTypeSymbol ?? scope?.ContainingType;

        while (enclosing != null)
        {
            if (HasMissingBase(enclosing))
                return true;

            enclosing = enclosing.ContainingType;
        }

        return false;
    }

    private bool GloballyQualified(MemberAccessExpressionSyntax access)
    {
        var first = access.Expression.GetFirstToken();
        var separator = first.GetNextToken();

        return first.Text == "global" && separator.IsKind(SyntaxKind.ColonColonToken);
    }

    private bool HasMissingBase(INamedTypeSymbol type)
    {
        var current = type.BaseType;

        while (current != null)
        {
            if (current.TypeKind == TypeKind.Error)
                return true;

            current = current.BaseType;
        }

        return false;
    }

    private bool IsAlias(SimpleNameSyntax name, SemanticModel model)
    {
        return name is IdentifierNameSyntax identifier &&
            (model.GetAliasInfo(identifier) != null || name.Parent is NameEqualsSyntax);
    }

    private ISymbol? Resolve(SemanticModel model, SimpleNameSyntax name, ISymbol selected)
    {
        var symbol = relations.Resolve(model, name);

        if (selected is INamedTypeSymbol && symbol is IMethodSymbol { MethodKind: MethodKind.Constructor } constructor)
            return constructor.ContainingType.OriginalDefinition;

        return symbol;
    }

    private bool UnrelatedGroup(SemanticModel model, SimpleNameSyntax name, HashSet<ISymbol> family)
    {
        var info = model.GetSymbolInfo(name);

        if (info.CandidateReason != CandidateReason.MemberGroup || info.CandidateSymbols.Length == 0)
            return false;

        return !info.CandidateSymbols.Any(s => family.Contains(s.OriginalDefinition));
    }

    private bool InferredProjection(SimpleNameSyntax name)
    {
        var parent = name.Parent is MemberAccessExpressionSyntax access && access.Name == name ? access.Parent : name.Parent;

        return parent is AnonymousObjectMemberDeclaratorSyntax { NameEquals: null }
            or ArgumentSyntax { NameColon: null, Parent: TupleExpressionSyntax };
    }

    private bool InNameOf(SimpleNameSyntax name)
    {
        return name
            .Ancestors()
            .OfType<InvocationExpressionSyntax>()
            .Any(i => i.Expression.ToString() == "nameof");
    }

    private Result<ArgumentChanges> RewriteArguments(
        InvocationExpressionSyntax call,
        IMethodSymbol selected,
        IMethodSymbol bound,
        MemberArguments options,
        SemanticModel model)
    {
        var changes = new ArgumentChanges();

        var arguments = call.ArgumentList.Arguments;

        foreach (var argument in arguments)
        {
            if (model.GetOperation(argument) is not IArgumentOperation { Parameter: { } parameter })
                return new Result<ArgumentChanges>.Failure("unresolved argument.");

            var ordinal = parameter.Ordinal;
            var original = selected.Parameters[ordinal].Name;

            var removeArgument = options.Operation == "--remove" && original == options.Value;

            if (removeArgument && !SafeToRemove(argument, model))
                return new Result<ArgumentChanges>.Failure("Cannot remove an argument with possible side effects.");

            if (removeArgument)
            {
                var index = arguments.IndexOf(argument);
                var remove = RemoveItem(arguments, index);
                changes.Edits.Add(remove);

                continue;
            }

            if (options.Operation == "--rename" && original == options.Value && argument.NameColon != null)
            {
                var rename = RefactoringEdit.Replace(argument.NameColon.Name, options.Argument);
                changes.Edits.Add(rename);
            }

            if (options.Operation == "--reorder" && argument.NameColon == null)
            {
                var label = RefactoringEdit.Insert(argument, argument.SpanStart, bound.Parameters[ordinal].Name + ": ");
                changes.Edits.Add(label);
            }

            if (ordinal == options.Position && MatchesLiteral(argument, options.From))
            {
                var replacement = RefactoringEdit.Replace(argument.Expression, options.To);
                changes.Edits.Add(replacement);
                changes.Replacements++;
            }
        }

        if (options.Operation == "--add")
        {
            var added = AddArgument(call, options);
            changes.Edits.Add(added);
        }

        return new Result<ArgumentChanges>.Success(changes);
    }

    private RefactoringEdit AddArgument(InvocationExpressionSyntax call, MemberArguments options)
    {
        var arguments = call.ArgumentList.Arguments;
        var prefix = arguments.Count == 0 ? "" : ", ";
        var label = arguments.Any(a => a.NameColon != null) ? options.Value.Split(' ')[1] + ": " : "";

        return RefactoringEdit.Insert(call, call.ArgumentList.CloseParenToken.SpanStart, prefix + label + options.Argument);
    }

    private bool SafeToRemove(ArgumentSyntax argument, SemanticModel model)
    {
        var symbol = model.GetSymbolInfo(argument.Expression).Symbol;
        var conversion = model.GetConversion(argument.Expression);

        if (conversion.IsUserDefined)
            return false;

        return argument.Expression is LiteralExpressionSyntax || symbol is ILocalSymbol or IParameterSymbol;
    }

    private bool MatchesLiteral(ArgumentSyntax argument, string from)
    {
        return argument.Expression.ToString() == from && argument.Expression is LiteralExpressionSyntax;
    }

    private Result<ChangeMembersResult> Failure<T>(ISymbol member, Result<T> result) where T : notnull
    {
        var failure = result.PropagateFailure<ChangeMembersResult>();

        return new Result<ChangeMembersResult>.Failure($"{member}: {failure.Error}");
    }
}
