using EditBear.Writing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Generation;

public class ExtractTypesUseCase(SourceWriter writer, GenerationRules rules)
{
    public string? Execute(List<string> args, GenerationPlan plan, bool enums)
    {
        var all = !enums && args.FirstOrDefault() == "--all";
        var index = all ? 1 : 0;
        var noun = enums ? "enum" : "type";
        if (index >= args.Count)
        {
            return "Supply one or more .cs sources.";
        }

        while (index < args.Count)
        {
            var path = args[index++];
            var start = index;
            while (index < args.Count && !IsSource(args[index]))
            {
                index++;
            }

            if (!IsSource(path) || all && start != index)
            {
                return "Expected a .cs source.";
            }

            if (!all && start == index)
            {
                return $"Supply at least one {noun} per source.";
            }

            var names = all ? null : args[start..index];
            var failure = PlanFile(path, names, enums, plan);
            if (failure != null)
            {
                return failure;
            }
        }

        var count = plan.Changes.Count(x => x.Original == null) + plan.Reused.Count;
        plan.Action = count == 1 ? $"extracted 1 {noun}" : $"extracted {count} {noun}s";
        return null;
    }

    private bool IsSource(string path) => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase);

    private string? PlanFile(string path, List<string>? names, bool enums, GenerationPlan plan)
    {
        var source = writer.Read(path);
        var tree = CSharpSyntaxTree.ParseText(source);
        var root = tree.GetCompilationUnitRoot();
        if (root.ContainsDiagnostics)
        {
            return $"Unsupported syntax in {path}.";
        }

        if (root.ContainsDirectives)
        {
            return "Files containing preprocessor directives are unsupported.";
        }

        if (root.Members is not [FileScopedNamespaceDeclarationSyntax scope])
        {
            return "Expected a file-scoped namespace.";
        }

        var types = scope.Members.OfType<BaseTypeDeclarationSyntax>().ToList();
        if (types.Any(x => x.Modifiers.Any(SyntaxKind.FileKeyword)))
        {
            return "Cannot split a source containing file-local types.";
        }

        var stem = Path.GetFileNameWithoutExtension(path);
        names ??= types.Where(x => x is ClassDeclarationSyntax or RecordDeclarationSyntax)
            .Select(x => x.Identifier.ValueText).Where(name => name != stem).ToList();
        if (names.Count == 0)
        {
            return "No top-level classes or records to extract.";
        }

        if (names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Count)
        {
            return "Found duplicate destination names.";
        }

        var selected = new List<BaseTypeDeclarationSyntax>();
        foreach (var name in names)
        {
            var matches = types.Where(x => x.Identifier.ValueText == name).ToList();
            if (matches.Count > 1)
            {
                return $"Target {name} is ambiguous.";
            }

            if (matches.Count == 0 || !Eligible(matches[0], enums))
            {
                return $"Missing top-level declaration for {name}.";
            }

            if (rules.Reserved(name))
            {
                return $"{name} is not a supported type file name.";
            }

            if (matches[0].Modifiers.Any(SyntaxKind.PartialKeyword))
            {
                return $"Cannot move partial declaration {name}.";
            }

            selected.Add(matches[0]);
        }

        var remaining = source;
        foreach (var type in selected.OrderByDescending(x => x.FullSpan.Start))
        {
            var start = type.FullSpan.Start;
            if (enums)
            {
                var trivia = type.GetLeadingTrivia().TakeWhile(item => item.IsKind(SyntaxKind.EndOfLineTrivia));
                start += trivia.Sum(item => item.FullSpan.Length);
            }

            remaining = remaining.Remove(start, type.FullSpan.End - start);
        }

        plan.Changes.Add(new SourceChange { Path = path, Original = source, Text = remaining });
        var directory = Path.GetDirectoryName(path) ?? "";
        var folder = enums ? Path.Combine(directory, "Types") : directory;
        var header = CopyHeader(root, scope, source);
        foreach (var type in selected)
        {
            var destination = Path.Combine(folder, type.Identifier.ValueText + ".cs");
            var declaration = type.ToFullString();
            var text = header + declaration;
            if (enums)
            {
                var newline = rules.Newline(source);
                text = header.TrimEnd() + newline + newline + declaration.TrimStart('\r', '\n');
            }

            var fullPath = Path.GetFullPath(destination);
            if (File.Exists(destination) && !enums)
            {
                var conflict = CheckExisting(plan, fullPath, text);
                if (conflict != null)
                {
                    return conflict;
                }

                continue;
            }

            plan.Changes.Add(new SourceChange { Path = destination, Text = text, EncodingSource = path });
        }

        return null;
    }

    private string? CheckExisting(GenerationPlan plan, string path, string text)
    {
        var isSource = plan.Changes.Any(change => Path.GetFullPath(change.Path).Equals(path, StringComparison.OrdinalIgnoreCase));
        if (isSource || new FileInfo(path).LinkTarget != null || writer.Read(path) != text || !plan.Reused.TryAdd(path, text))
        {
            return $"'{path}' conflicts with the requested extraction.";
        }

        return null;
    }

    private bool Eligible(BaseTypeDeclarationSyntax type, bool enums) =>
        enums ? type is EnumDeclarationSyntax : type is ClassDeclarationSyntax or RecordDeclarationSyntax;

    private string CopyHeader(CompilationUnitSyntax root, FileScopedNamespaceDeclarationSyntax scope, string source)
    {
        var header = source[..scope.Members[0].FullSpan.Start];
        var omitted = root.Usings.Where(x => !x.GlobalKeyword.IsKind(SyntaxKind.None))
            .Cast<SyntaxNode>().Concat(root.AttributeLists);
        foreach (var part in omitted.OrderByDescending(x => x.FullSpan.Start))
        {
            header = header.Remove(part.FullSpan.Start, part.FullSpan.Length);
        }

        return header;
    }
}
