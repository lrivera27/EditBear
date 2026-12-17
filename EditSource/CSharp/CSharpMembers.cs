using System.Security;
using System.Text;
using System.Xml;
using EditBear.FileEdits;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.EditSource;

internal static class CSharpMembers
{
    internal static SourceEditContent Add(string source, string code, string newline)
    {
        code = code.Trim();
        if (SyntaxFactory.ParseMemberDeclaration(code) is not MethodDeclarationSyntax method
            || method.ContainsDiagnostics || method.ContainsDirectives
            || method.Body == null && method.ExpressionBody == null)
        {
            return Failure("Supply one complete C# method with a body and compatible modifiers.");
        }

        var selection = FindTarget(source);
        if (selection.Node is not { } target)
        {
            return Failure(selection.Error);
        }

        var names = UsedNames(target);
        var error = ValidateMethod(target, method, names, allowMultiline: false);
        if (error.Length > 0)
        {
            return Failure(error);
        }

        var indent = MemberIndent(target);
        var block = SourceIndentation.Apply(code, indent, newline);
        return AppendMethods(source, target, block, newline);
    }

    private static string ValidateMethod(
        ClassDeclarationSyntax target,
        MethodDeclarationSyntax method,
        HashSet<string> names,
        bool allowMultiline)
    {
        if (target.Modifiers.Any(SyntaxKind.StaticKeyword) && !method.Modifiers.Any(SyntaxKind.StaticKeyword))
        {
            return "Supply one complete C# method with a body and compatible modifiers.";
        }

        if (!allowMultiline && method.DescendantTokens().Any(token => token.Text.AsSpan().IndexOfAny("\r\n\f\u0085\u2028\u2029") >= 0))
        {
            return "Use an exact edit for multiline string literals.";
        }

        if (!names.Add(method.Identifier.ValueText))
        {
            return $"'{method.Identifier}' is already used in '{target.Identifier}'. If adding calls in this edit, add the method first.";
        }

        return string.Empty;
    }

    internal static SourceEditContent InsertMethods(
        string source,
        List<MethodDeclarationSyntax> methods,
        string anchorName,
        bool before,
        bool allowMultiline)
    {
        var selection = FindTarget(source);
        if (selection.Node is not { } target)
        {
            return Failure(selection.Error);
        }

        var names = UsedNames(target);
        var newline = FileContent.GetLineBreak(source);
        var indent = MemberIndent(target);
        var declarations = new List<string>();
        foreach (var method in methods)
        {
            var error = ValidateMethod(target, method, names, allowMultiline);
            if (error.Length > 0)
            {
                return Failure(error);
            }

            var declaration = FormatMethod(method, indent, newline);
            declarations.Add(declaration);
        }

        var block = string.Join(newline + newline, declarations);
        if (anchorName.Length == 0)
        {
            return AppendMethods(source, target, block, newline);
        }

        var selector = new MethodSelector(anchorName);
        var anchors = target.Members.OfType<MethodDeclarationSyntax>()
            .Where(member => selector.MatchesName(target.Identifier.ValueText, member.Identifier.ValueText))
            .Where(member => CSharpMethod.MatchesSignature(selector, member))
            .Take(2).ToList();
        if (anchors is not [var anchor])
        {
            return Failure($"Choose one destination method for '{anchorName}'. Include parameter types for overloads.");
        }

        // Keep documentation and trailing comments with their original method
        var position = before ? anchor.FullSpan.Start : anchor.FullSpan.End;
        var line = anchor.SyntaxTree.GetText().Lines.GetLineFromPosition(position);
        block += newline;
        var index = target.Members.IndexOf(anchor) + (before ? 0 : 1);
        if (UsesBlankLines(target, index))
        {
            // The next member already owns the original blank line
            if (index > 0)
            {
                block = newline + block;
            }
            else
            {
                var leadingTrivia = anchor.GetLeadingTrivia();
                if (!StartsWithBlankLine(leadingTrivia))
                {
                    block += newline;
                }
            }
        }

        if (line.Start != position)
        {
            var followingIndent = position == target.CloseBraceToken.SpanStart ? Indent(target.Keyword) : indent;
            block = newline + block + followingIndent;
        }

        var updated = source.Insert(position, block);
        return Validate(updated);
    }

    private static string FormatMethod(MethodDeclarationSyntax method, string indent, string newline)
    {
        var text = method.SyntaxTree.GetText();
        var first = text.Lines.GetLineFromPosition(method.SpanStart);
        var oldIndent = SourceIndentation.Leading(first);
        var declaration = method.ToFullString();
        var lines = SourceText.From(declaration).Lines;
        var block = new StringBuilder();
        foreach (var line in lines)
        {
            var part = line.ToString();
            if (line.Start > 0)
            {
                // Preserve the original newline and whitespace inside raw and verbatim literal tokens
                var previous = method.FullSpan.Start + line.Start - 1;
                if (method.FindToken(previous).Span.Contains(previous))
                {
                    var priorLine = lines[line.LineNumber - 1];
                    block.Append(declaration, priorLine.End, line.End - priorLine.End);
                    continue;
                }

                block.Append(newline);
            }

            if (!string.IsNullOrWhiteSpace(part))
            {
                var relative = part.StartsWith(oldIndent, StringComparison.Ordinal) ? part[oldIndent.Length..] : part;
                block.Append(indent).Append(relative);
            }
        }

        return indent + block.ToString().Trim();
    }

    private static SourceEditContent AppendMethods(string source, ClassDeclarationSyntax target, string block, string newline)
    {
        if (UsesBlankLines(target, target.Members.Count) && !StartsWithBlankLine(target.CloseBraceToken.LeadingTrivia))
        {
            block = newline + block;
        }

        return AppendBlock(source, target, block, newline);
    }

    private static bool UsesBlankLines(ClassDeclarationSyntax target, int insertionIndex)
    {
        if (target.Members.Count < 2)
        {
            return false;
        }

        // At either end of the class, copy the nearest gap between two members
        var next = Math.Clamp(insertionIndex, 1, target.Members.Count - 1);
        var leadingTrivia = target.Members[next].GetLeadingTrivia();
        return StartsWithBlankLine(leadingTrivia);
    }

    private static bool StartsWithBlankLine(SyntaxTriviaList trivia)
    {
        var first = trivia.FirstOrDefault(item => !item.IsKind(SyntaxKind.WhitespaceTrivia));
        return first.IsKind(SyntaxKind.EndOfLineTrivia);
    }

    internal static PropertyDeclarationSyntax? ReadProperty(string declaration)
    {
        var parts = declaration.Split('=', 2, StringSplitOptions.TrimEntries);
        var initial = parts.Length == 2 ? $" = {parts[1]};" : string.Empty;
        var code = $"public {parts[0]} {{ get; set; }}{initial}";
        if (declaration.AsSpan().IndexOfAny("\r\n\f\u0085\u2028\u2029") >= 0
            || SyntaxFactory.ParseMemberDeclaration(code) is not PropertyDeclarationSyntax property
            || property.ContainsDiagnostics || property.ContainsDirectives
            || property.Modifiers.Count != 1 || property.ExplicitInterfaceSpecifier != null
            || property.Type.ToString() == "void" || property.Type is RefTypeSyntax or PointerTypeSyntax
            || property.DescendantTrivia().Any(trivia => !trivia.IsKind(SyntaxKind.WhitespaceTrivia)))
        {
            return null;
        }

        return property;
    }

    internal static SourceEditContent Properties(string source, List<string> declarations, string newline)
    {
        var selection = FindTarget(source);
        if (selection.Node is not { } target)
        {
            return Failure(selection.Error);
        }

        if (declarations.Count == 0 || target.Modifiers.Any(SyntaxKind.StaticKeyword))
        {
            return Failure("Supply properties for a nonstatic class.");
        }

        var names = UsedNames(target);
        var properties = new List<string>();
        foreach (var declaration in declarations)
        {
            var property = ReadProperty(declaration);
            if (property == null)
            {
                return Failure("Supply each property as 'Type Name' or 'Type Name = expression'.");
            }

            if (!names.Add(property.Identifier.ValueText))
            {
                return Failure($"'{property.Identifier}' is already used in '{target.Identifier}'.");
            }

            properties.Add(property.ToFullString());
        }

        return Append(source, target, string.Join(newline, properties), newline);
    }

    internal static SourceEditContent AddDependency(string source, string type, string newline, int? position)
    {
        var selection = FindTarget(source);
        if (selection.Node is not { } target)
        {
            return Failure(selection.Error);
        }

        if (type.Length == 0 || !char.IsUpper(type[0]) || !SyntaxFacts.IsValidIdentifier(type)
            || target.Modifiers.Any(SyntaxKind.StaticKeyword) || target.ParameterList != null)
        {
            return Failure("Use a simple dependency name and a nonstatic class without a primary constructor.");
        }

        var parameter = DependencyParameter(type);
        return InsertDependency(source, target, type, parameter, newline, position);
    }

    internal static string DependencyParameter(string type)
    {
        var name = type.Length > 1 && type[0] == 'I' && char.IsUpper(type[1]) ? type[1..] : type;
        return char.ToLowerInvariant(name[0]) + name[1..];
    }

    internal static SourceEditContent InsertDependency(
        string source,
        ClassDeclarationSyntax target,
        string type,
        string parameter,
        string newline,
        int? position = null,
        string? parameterDoc = null)
    {
        if (target.ParameterList != null || !target.OpenBraceToken.IsKind(SyntaxKind.OpenBraceToken))
        {
            return Failure("Choose a class with braces and no primary constructor.");
        }

        var field = "_" + parameter;
        var constructors = target.Members.OfType<ConstructorDeclarationSyntax>()
            .Where(candidate => !candidate.Modifiers.Any(SyntaxKind.StaticKeyword)).ToList();
        if (constructors.Count > 1 || UsesIdentifier(target, field))
        {
            return Failure($"Choose a class with at most one instance constructor and no '{field}' references.");
        }

        if (parameterDoc != null)
        {
            if (constructors.Count == 0)
            {
                return Failure("--param-doc requires an existing constructor with documented parameters.");
            }

            if (string.IsNullOrWhiteSpace(parameterDoc) || parameterDoc.AsSpan().IndexOfAny(FileContent.LineBreakCharacters) >= 0)
            {
                return Failure("Use one nonblank line of plain text for --param-doc.");
            }

            try
            {
                XmlConvert.VerifyXmlChars(parameterDoc);
            }
            catch (XmlException)
            {
                return Failure("Use valid XML characters for --param-doc.");
            }
        }

        var count = constructors.FirstOrDefault()?.ParameterList.Parameters.Count ?? 0;
        var index = position - 1 ?? count;
        if (index < 0 || index > count)
        {
            return Failure($"Choose a constructor --position from 1 through {count + 1}.");
        }

        var declaration = $"private readonly {type} {field};";
        var assignment = $"{field} = {parameter};";
        var argument = $"{type} {parameter}";
        var indent = MemberIndent(target);
        var classIndent = Indent(target.Keyword);
        var unit = indent[classIndent.Length..];
        if (constructors.Count == 0)
        {
            var constructor = $"public {target.Identifier}({argument}){newline}{{{newline}{unit}{assignment}{newline}}}";
            return Append(source, target, declaration + newline + newline + constructor, newline);
        }

        var constructorToEdit = constructors[0];
        var parameters = constructorToEdit.ParameterList.Parameters;
        if (constructorToEdit.Body == null || constructorToEdit.Initializer?.ThisOrBaseKeyword.IsKind(SyntaxKind.ThisKeyword) == true
            || parameters.Any(item => item.Default != null || item.Modifiers.Any(SyntaxKind.ParamsKeyword)))
        {
            return Failure("Choose a block constructor without optional or params arguments.");
        }

        if (parameters.Any(item => item.Type?.ToString() == type)
            || UsesIdentifier(constructorToEdit, parameter))
        {
            return Failure($"Constructor already uses '{type}' or '{parameter}'.");
        }

        // Insert from right to left so the original syntax positions remain valid
        var updated = InsertFirst(source, constructorToEdit.Body.OpenBraceToken, indent + unit, assignment, newline);
        if (index < count)
        {
            var insertion = BeforeParameter(parameters[index], argument);
            updated = updated.Insert(parameters[index].SpanStart, insertion);
        }
        else
        {
            var end = constructorToEdit.ParameterList.CloseParenToken.SpanStart;
            updated = updated.Insert(end, count == 0 ? argument : ", " + argument);
        }

        var documented = InsertParameterDoc(updated, constructorToEdit, index, parameter, newline, parameterDoc);
        if (documented == null)
        {
            return Failure("Use one well-formed /// <param> line per constructor parameter in declaration order.");
        }

        updated = InsertFirst(documented, target.OpenBraceToken, indent, declaration, newline);
        return Validate(updated);
    }

    internal static string ParameterSuffix(SyntaxNode? last, string value)
    {
        return last == null ? value : ParameterSeparator(last) + value;
    }

    internal static string BeforeParameter(SyntaxNode next, string value)
    {
        return value + ParameterSeparator(next);
    }

    private static string ParameterSeparator(SyntaxNode neighbor)
    {
        var text = neighbor.SyntaxTree.GetText();
        var line = text.Lines.GetLineFromPosition(neighbor.SpanStart);
        var linePrefix = TextSpan.FromBounds(line.Start, neighbor.SpanStart);
        var prefix = text.ToString(linePrefix);
        if (!string.IsNullOrWhiteSpace(prefix) || line.LineNumber == 0)
        {
            return ", ";
        }

        var previous = text.Lines[line.LineNumber - 1];
        var span = TextSpan.FromBounds(previous.End, line.Start);
        var newline = text.ToString(span);
        return "," + newline + prefix;
    }

    private static string? InsertParameterDoc(
        string updated,
        ConstructorDeclarationSyntax constructor,
        int index,
        string parameter,
        string newline,
        string? parameterDoc)
    {
        var comments = constructor.GetLeadingTrivia().Select(trivia => trivia.GetStructure())
            .OfType<DocumentationCommentTriviaSyntax>().ToList();
        if (!comments.SelectMany(comment => comment.DescendantNodes()).OfType<XmlNameSyntax>()
            .Any(name => name.LocalName.ValueText == "param"))
        {
            return parameterDoc == null ? updated : null;
        }

        if (comments is not [var docs] || !docs.IsKind(SyntaxKind.SingleLineDocumentationCommentTrivia))
        {
            return null;
        }

        // Roslyn normally parses XML without reporting malformed tags
        var options = CSharpParseOptions.Default.WithDocumentationMode(DocumentationMode.Diagnose);
        var parsed = CSharpSyntaxTree.ParseText(docs.ToFullString(), options);
        if (parsed.GetRoot().ContainsDiagnostics)
        {
            return null;
        }

        var entries = docs.Content.Where(node => node is XmlElementSyntax { StartTag.Name.LocalName.ValueText: "param" }
            or XmlEmptyElementSyntax { Name.LocalName.ValueText: "param" }).ToList();
        var parameters = constructor.ParameterList.Parameters;
        if (entries.Count == 0 || entries.Count != parameters.Count)
        {
            return null;
        }

        var lines = constructor.SyntaxTree.GetText().Lines;
        for (var i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            var line = lines.GetLineFromPosition(entry.SpanStart);
            var attributes = entry is XmlElementSyntax element ? element.StartTag.Attributes : ((XmlEmptyElementSyntax)entry).Attributes;
            if (attributes is not [XmlNameAttributeSyntax name]
                || name.Identifier.Identifier.ValueText != parameters[i].Identifier.ValueText
                || entry.Span.End > line.End || updated[line.Start..entry.SpanStart].Trim() != "///"
                || !updated.AsSpan(entry.Span.End, line.End - entry.Span.End).IsWhiteSpace())
            {
                return null;
            }
        }

        var append = index == entries.Count;
        var neighbor = append ? entries[^1] : entries[index];
        var anchor = lines.GetLineFromPosition(neighbor.SpanStart);
        var prefix = updated[anchor.Start..neighbor.SpanStart];
        var position = append ? anchor.EndIncludingLineBreak : anchor.Start;
        var description = SecurityElement.Escape(parameterDoc);
        return updated.Insert(position, $"{prefix}<param name=\"{parameter}\">{description}</param>{newline}");
    }

    private static SyntaxSelection<ClassDeclarationSyntax> FindTarget(string source)
    {
        var parsed = CSharpMethod.Parse(source);
        if (parsed.Node is not { } root)
        {
            return new SyntaxSelection<ClassDeclarationSyntax> { Error = parsed.Error };
        }

        var classes = root.DescendantNodes().OfType<ClassDeclarationSyntax>()
            .Where(candidate => candidate.Parent is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax)
            .Take(2).ToList();
        if (classes is not [var target] || target.Modifiers.Any(SyntaxKind.PartialKeyword)
            || !target.OpenBraceToken.IsKind(SyntaxKind.OpenBraceToken))
        {
            return new SyntaxSelection<ClassDeclarationSyntax> { Error = "Choose one top-level, nonpartial C# class with braces." };
        }

        return new SyntaxSelection<ClassDeclarationSyntax> { Node = target };
    }

    private static bool UsesIdentifier(SyntaxNode node, string name)
    {
        return node.DescendantTokens().Any(token => token.IsKind(SyntaxKind.IdentifierToken) && token.ValueText == name);
    }

    private static HashSet<string> UsedNames(ClassDeclarationSyntax target)
    {
        // A new declaration could shadow an imported or inherited identifier
        return target.DescendantTokens()
            .Where(token => token.IsKind(SyntaxKind.IdentifierToken))
            .Select(token => token.ValueText)
            .ToHashSet(StringComparer.Ordinal);
    }

    private static SourceEditContent Append(string source, ClassDeclarationSyntax target, string code, string newline)
    {
        var indent = MemberIndent(target);
        var block = SourceIndentation.Apply(code, indent, newline);
        return AppendBlock(source, target, block, newline);
    }

    private static SourceEditContent AppendBlock(string source, ClassDeclarationSyntax target, string block, string newline)
    {
        var close = target.CloseBraceToken;
        var line = close.SyntaxTree!.GetText().Lines.GetLineFromPosition(close.SpanStart);
        if (source.AsSpan(line.Start, close.SpanStart - line.Start).IsWhiteSpace())
        {
            var appended = source.Insert(line.Start, block + newline);
            return Validate(appended);
        }

        var closingIndent = Indent(target.Keyword);
        var updated = source.Insert(close.SpanStart, newline + block + newline + closingIndent);
        return Validate(updated);
    }

    private static string InsertFirst(string source, SyntaxToken open, string indent, string code, string newline)
    {
        if (open.TrailingTrivia.LastOrDefault().IsKind(SyntaxKind.EndOfLineTrivia))
        {
            return source.Insert(open.FullSpan.End, indent + code + newline);
        }

        var separator = open.TrailingTrivia.Count == 0 ? " " : string.Empty;
        return source.Insert(open.Span.End, " " + code + separator);
    }

    private static string MemberIndent(ClassDeclarationSyntax target)
    {
        var indent = Indent(target.Keyword);
        if (target.Members.Count == 0)
        {
            return indent + SourceIndentation.Unit(indent);
        }

        var firstToken = target.Members[0].GetFirstToken();
        var existing = Indent(firstToken);
        return existing.Length > indent.Length ? existing : indent + SourceIndentation.Unit(indent);
    }

    private static string Indent(SyntaxToken token)
    {
        var line = token.SyntaxTree!.GetText().Lines.GetLineFromPosition(token.SpanStart);
        return SourceIndentation.Leading(line);
    }

    private static SourceEditContent Validate(string source)
    {
        var error = CSharpMethod.Parse(source).Error;
        return error.Length == 0
            ? new SourceEditContent { RemainingSource = source }
            : Failure(error);
    }

    private static SourceEditContent Failure(string error)
    {
        return new SourceEditContent { Error = error };
    }
}
