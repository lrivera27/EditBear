using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public class PropagateUseCase
{
    private const string Invalid = "Supply two C# classes, properties and direct mappings.";

    public Result<RefactoringPlan> Execute(RefactoringPlan plan, List<string> args)
    {
        var propagation = new Propagation();
        var error = Parse(plan, args, propagation);
        if (error != null)
        {
            return new Result<RefactoringPlan>.Failure(error);
        }

        if (propagation.Discover && plan.Compilation.GetDeclarationDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error))
        {
            return new Result<RefactoringPlan>.Failure("Resolve errors in declarations first.");
        }

        foreach (var model in propagation.Models)
        {
            var issue = Declare(plan, propagation, model);
            if (issue != null)
            {
                return new Result<RefactoringPlan>.Failure(issue);
            }
        }

        foreach (var tree in propagation.Mappers)
        {
            var before = propagation.Mappings;
            var semantic = plan.Model(tree);
            foreach (var method in tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>())
            {
                var failure = Map(plan, propagation, semantic, method);
                if (failure != null)
                {
                    return new Result<RefactoringPlan>.Failure(failure);
                }
            }

            if (!propagation.Discover && before == propagation.Mappings)
            {
                return new Result<RefactoringPlan>.Failure($"No direct mapping in {tree.FilePath}.");
            }
        }

        if (propagation.Mappings == 0 || propagation.Overrides.Keys.Any(key => !propagation.Used.Contains(key)))
        {
            return new Result<RefactoringPlan>.Failure("Missing mapping or unused --set.");
        }

        var ordered = propagation.Models.Select(m => m.SyntaxTree.FilePath).ToList();
        var mappings = plan.Edits.Keys.Count(tree => propagation.Mappers.Contains(tree) && !ordered.Contains(tree.FilePath));
        var files = plan.Files.OrderBy(file => ordered.Contains(file.Path) ? ordered.IndexOf(file.Path) : ordered.Count).ToList();
        plan.Files.Clear();
        plan.Files.AddRange(files);
        var properties = propagation.Properties.Count == 1 ? propagation.Properties.Keys.First() : $"{propagation.Properties.Count} properties";
        var paths = mappings == 1 ? "1 mapping file" : $"{mappings} mapping files";
        plan.Summary.Add($"propagated {properties} through the model, DTO and {paths}");
        return new Result<RefactoringPlan>.Success(plan);
    }

    private string? Parse(RefactoringPlan plan, List<string> args, Propagation propagation)
    {
        var map = args.FindIndex(a => a is "--map" or "--map-all");
        if (map < 4)
        {
            return Invalid;
        }

        propagation.Discover = args[map] == "--map-all";
        var multiple = args[3] == "--properties";
        if (!multiple && (map != 4 || propagation.Discover) || multiple && map < 5)
        {
            return Invalid;
        }

        var models = multiple ? args[1..3] : args[2..4];
        foreach (var name in models)
        {
            var classes = propagation.Discover
                ? plan.Owners(name).SelectMany(t => t.DeclaringSyntaxReferences).Select(r => r.GetSyntax()).OfType<ClassDeclarationSyntax>().ToList()
                : plan.Tree(name)?.GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>().ToList();
            if (classes is not [var node] || node.Modifiers.Any(SyntaxKind.PartialKeyword) || node.Modifiers.Any(SyntaxKind.StaticKeyword))
            {
                return $"Expected one C# class {name}.";
            }

            var semantic = plan.Model(node.SyntaxTree);
            if (semantic.GetDeclaredSymbol(node) is not INamedTypeSymbol type || propagation.Models.Contains(node))
            {
                return Invalid;
            }

            propagation.Models.Add(node);
            propagation.Types.Add(type);
        }

        if (propagation.Types.Any(t => t.IsGenericType) || propagation.Types[0].Name == propagation.Types[1].Name ||
            !SymbolEqualityComparer.Default.Equals(propagation.Types[0].ContainingNamespace, propagation.Types[1].ContainingNamespace))
        {
            return "Choose distinct non-generic classes in the same namespace.";
        }

        propagation.Multiple = multiple;
        var declarations = multiple ? args[4..map] : args[1..2];
        foreach (var declaration in declarations)
        {
            var issue = Property(plan, propagation, declaration);
            if (issue != null)
            {
                return issue;
            }
        }

        var set = args.IndexOf("--set", map);
        var files = set < 0 ? args[(map + 1)..] : args[(map + 1)..set];
        if (propagation.Discover != (files.Count == 0))
        {
            return Invalid;
        }

        foreach (var file in files)
        {
            if (!file.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
            {
                return Invalid;
            }

            if (plan.Tree(file) is not SyntaxTree tree)
            {
                return $"Could not find {file}.";
            }

            if (propagation.Mappers.Contains(tree))
            {
                return $"{file} affected by multiple steps.";
            }

            propagation.Mappers.Add(tree);
        }

        if (propagation.Discover)
        {
            propagation.Mappers.AddRange(plan.Compilation.SyntaxTrees);
        }

        var options = set < 0 ? [] : args[set..];
        while (options.Count > 0)
        {
            if (options is not ["--set", var key, var value, .. var rest] || !propagation.Overrides.TryAdd(key, value))
            {
                return "Invalid or duplicate --set.";
            }

            options = rest;
        }

        return null;
    }

    private string? Property(RefactoringPlan plan, Propagation propagation, string declaration)
    {
        var field = SyntaxFactory.ParseMemberDeclaration(declaration + ";");
        if (field is not FieldDeclarationSyntax { Declaration.Variables.Count: 1, ContainsDiagnostics: false } parsed ||
            parsed.Modifiers.Count != 0 || parsed.AttributeLists.Count != 0 || parsed.ContainsDirectives ||
            !propagation.Multiple && parsed.Declaration.Type is not PredefinedTypeSyntax)
        {
            return "Supply one primitive property.";
        }

        var variable = parsed.Declaration.Variables[0];
        var name = variable.Identifier.ValueText;
        var value = variable.Initializer == null ? "" : " " + variable.Initializer + ";";
        var text = $"public {parsed.Declaration.Type} {name} {{ get; set; }}{value}";
        return plan.Identifier(name) && propagation.Properties.TryAdd(name, text) ? null : "Invalid or duplicate property.";
    }

    private string? Declare(RefactoringPlan plan, Propagation propagation, ClassDeclarationSyntax model)
    {
        var type = propagation.Types[propagation.Models.IndexOf(model)];
        if (propagation.Properties.Keys.Any(name => type.GetMembers(name).Length != 0))
        {
            return $"Existing property on {type}.";
        }

        var separator = Separator(plan, model, model.OpenBraceToken, model.CloseBraceToken);
        var members = string.Join(separator, propagation.Properties.Values);
        if (separator == " ")
        {
            var newline = plan.Newline(model);
            var declarations = string.Join(newline + "    ", propagation.Properties.Values);
            plan.Insert(model, model.CloseBraceToken.SpanStart, newline + "    " + declarations + newline);
            return null;
        }

        plan.Insert(model, model.OpenBraceToken.Span.End, separator + members);
        return null;
    }

    private string? Map(
        RefactoringPlan plan,
        Propagation propagation,
        SemanticModel semantic,
        MethodDeclarationSyntax method)
    {
        var symbol = semantic.GetDeclaredSymbol(method);
        if (symbol == null || !propagation.Types.Contains(symbol.ReturnType, SymbolEqualityComparer.Default))
        {
            return null;
        }

        var source = propagation.Types.First(t => !SymbolEqualityComparer.Default.Equals(t, symbol.ReturnType));
        if (!symbol.Parameters.Any(p => SymbolEqualityComparer.Default.Equals(p.Type, source)))
        {
            return null;
        }

        var result = method.ExpressionBody?.Expression ?? (method.Body?.Statements is [ReturnStatementSyntax single] ? single.Expression : null);
        if (symbol.Parameters.Length != 1)
        {
            return $"Choose one input for {symbol}.";
        }

        if (method.ReturnType is not IdentifierNameSyntax || result is not BaseObjectCreationExpressionSyntax { Initializer: { } initializer } ||
            !SymbolEqualityComparer.Default.Equals(semantic.GetTypeInfo(result).Type, symbol.ReturnType))
        {
            return $"Unsupported projection {symbol}.";
        }

        var assignments = initializer.Expressions.OfType<AssignmentExpressionSyntax>().ToList();
        if (assignments.Count != initializer.Expressions.Count || assignments.Any(a => propagation.Properties.ContainsKey(a.Left.ToString())) ||
            assignments.Select(a => a.Left.ToString()).Distinct().Count() != assignments.Count)
        {
            return "Unsupported or duplicate assignments.";
        }

        var parameter = method.ParameterList.Parameters[0].Identifier.Text;
        foreach (var assignment in assignments)
        {
            var input = parameter + "." + assignment.Left;
            var expression = assignment.Right.ToString();
            var form = expression.Replace(input, "value");
            if (expression != input && (!propagation.Multiple || expression == form || Transform(form, input) != expression))
            {
                return $"Expected direct projection in {symbol}.";
            }
        }

        var values = new List<string>();
        foreach (var property in propagation.Properties.Keys)
        {
            var key = $"{symbol.ReturnType.Name}.{property}";
            var input = $"{parameter}.{property}";
            var value = input;
            if (propagation.Overrides.TryGetValue(key, out var expression))
            {
                value = Transform(expression, input);
                propagation.Used.Add(key);
            }

            if (value.Length == 0)
            {
                return $"Unsupported transformation for {key}.";
            }

            values.Add($"{property} = {value}");
        }

        var separator = Separator(plan, initializer, initializer.OpenBraceToken, initializer.CloseBraceToken);
        var trailing = initializer.Expressions.Count > 0 && initializer.Expressions.SeparatorCount == initializer.Expressions.Count;
        var suffix = trailing && separator != " " ? "," : "";
        var text = string.Join("," + separator, values) + suffix;
        var last = initializer.Expressions.LastOrDefault();
        var end = last?.Span.End ?? initializer.OpenBraceToken.Span.End;
        if (separator == " ")
        {
            var prefix = last == null ? " " : ", ";
            plan.Insert(initializer, end, prefix + text);
            propagation.Mappings++;
            return null;
        }

        if (!trailing && last != null)
        {
            plan.Insert(initializer, end, ",");
        }

        var position = initializer.SyntaxTree.GetText().Lines.GetLineFromPosition(initializer.CloseBraceToken.SpanStart).Start;
        var newline = plan.Newline(initializer);
        plan.Insert(initializer, position, separator[newline.Length..] + text + newline);
        propagation.Mappings++;
        return null;
    }

    private string Transform(string expression, string input)
    {
        var syntax = SyntaxFactory.ParseExpression(expression);
        if (syntax.ContainsDiagnostics || syntax.ContainsDirectives || syntax.DescendantTrivia().Any(t => !t.IsKind(SyntaxKind.WhitespaceTrivia)) ||
            syntax.DescendantNodesAndSelf().Any(n => n.IsKind(SyntaxKind.PreDecrementExpression) || n.IsKind(SyntaxKind.PreIncrementExpression)) ||
            syntax.DescendantNodesAndSelf().Any(n =>
            n is not (ConditionalExpressionSyntax or IdentifierNameSyntax or BinaryExpressionSyntax or ParenthesizedExpressionSyntax or LiteralExpressionSyntax or
                MemberAccessExpressionSyntax or InvocationExpressionSyntax or ArgumentListSyntax or ArgumentSyntax or PrefixUnaryExpressionSyntax)))
        {
            return "";
        }

        var names = syntax.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>()
            .Where(n => n.Parent is not MemberAccessExpressionSyntax access || access.Name != n).ToList();
        if (names.Count == 0 || names.Any(name => name.Identifier.ValueText != "value"))
        {
            return "";
        }

        var replacement = SyntaxFactory.ParseExpression(input);
        return syntax.ReplaceNodes(names, (name, _) => replacement.WithTriviaFrom(name)).ToString();
    }

    private string Separator(RefactoringPlan plan, SyntaxNode node, SyntaxToken open, SyntaxToken close)
    {
        var text = node.SyntaxTree.GetText();
        var line = text.Lines.GetLineFromPosition(close.SpanStart);
        if (line.Start <= open.SpanStart)
        {
            return " ";
        }

        var indent = new string(line.ToString().TakeWhile(char.IsWhiteSpace).ToArray());
        return plan.Newline(node) + indent + "    ";
    }
}
