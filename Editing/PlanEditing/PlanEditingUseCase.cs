using System.Collections.ObjectModel;
using EditBear.Writing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using VB = Microsoft.CodeAnalysis.VisualBasic.Syntax;

namespace EditBear.Editing;

public class PlanEditingUseCase(SourceWriter writer, List<string>? references = null)
    : IUseCase<PlanEditingRequest, EditingPlan>
{
    private const int MinimumBatch = 2;
    private const string DirectiveChange = "Cannot change preprocessor directives or conditional compilation.";
    private const string LineBreaks = "\r\n\v\f\u0085\u2028\u2029";

    public Result<EditingPlan> Execute(PlanEditingRequest request)
    {
        // Restrict every refactoring target to the current compilation before reading or planning
        if (request.Sources != null && !InScope(request.Groups, request.Sources))
            return new Result<EditingPlan>.Failure("An edit must stay within the current source scope.");

        try
        {
            // Read standalone files on first use and apply each group to the last planned text
            return PlanGroups(request);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or BadImageFormatException)
        {
            return new Result<EditingPlan>.Failure(exception.Message);
        }
    }

    private bool InScope(List<EditingGroup> groups, List<SourceChange> sources)
    {
        var paths = sources
            .Select(source => source.Path)
            .ToHashSet(SourcePaths.Comparer);

        return groups
            .SelectMany(group => group.Paths)
            .All(paths.Contains);
    }

    private SourceChange CopySource(SourceChange file)
    {
        return new SourceChange
        {
            Path = file.Path,
            Text = file.Text,
            Original = file.Original,
            EncodingSource = file.EncodingSource
        };
    }

    private Result<EditingPlan> PlanGroups(PlanEditingRequest request)
    {
        var changes = request.Sources?.ConvertAll(CopySource) ?? [];
        var byPath = changes.ToDictionary(file => Path.GetFullPath(file.Path), SourcePaths.Comparer);
        var bindings = new EditCompilation();
        var plan = new EditingPlan { Changes = changes };
        var steps = new Dictionary<string, int>(SourcePaths.Comparer);

        foreach (var group in request.Groups)
        {
            var completed = new EditGroupResult();

            for (var index = 0; index < group.Paths.Count; index++)
            {
                var path = group.Paths[index];
                var key = Path.GetFullPath(path);

                if (!byPath.TryGetValue(key, out var change))
                {
                    var original = writer.Read(path);
                    change = new SourceChange { Path = path, Original = original, Text = original };
                    changes.Add(change);
                    byPath.Add(key, change);
                }

                var previous = steps.GetValueOrDefault(key);
                var input = new PlanFileRequest
                {
                    File = change,
                    Sources = changes,
                    InMemory = request.Sources != null,
                    FileIndex = index,
                    PreviousSteps = previous,
                    Operations = group.Operations,
                    Check = request.Check
                };
                var edited = PlanFile(input, bindings);

                if (edited is not Result<FileEditResult>.Success { Value: var result })
                    return FileFailure(request.Groups, group, key, edited);

                change.Text = result.Text;
                steps[key] = previous + result.Steps.Count;
                completed.Steps.AddRange(result.Steps);

                if (result.Check)
                    plan.CheckedPaths.Add(change.Path);
            }

            var totals = CheckTotals(group.Operations, completed.Steps);

            if (totals is not Result<IReadOnlyDictionary<int, int>>.Success { Value: var verified })
                return totals.PropagateFailure<EditingPlan>();

            completed.ReplacementTotals = verified;
            plan.Groups.Add(completed);
        }

        return new Result<EditingPlan>.Success(plan);
    }

    private Result<FileEditResult> PlanFile(PlanFileRequest request, EditCompilation bindings)
    {
        var source = EditSource.Parse(request.File.Path, request.File.Text);
        var steps = new List<EditStep>();
        var batch = TryPlanIndependentPrefix(request, source);

        if (batch != null)
        {
            source = batch.Updated;
            steps.AddRange(batch.Steps);
        }

        // Resolve each dependent operation against the text left by its predecessor
        foreach (var operation in request.Operations.Skip(steps.Count))
        {
            var number = request.PreviousSteps + steps.Count + 1;
            var selected = SelectMethods(source, operation, request.FileIndex);

            if (selected is not Result<MethodTarget[]>.Success { Value: var methods })
                return ChangeFailure(number, selected);

            var planned = Replacements(source, operation, methods, request, bindings);

            if (planned is not Result<List<TextChange>>.Success { Value: var changes })
                return ChangeFailure(number, planned);

            var updated = source.WithChanges(changes);
            var error = ValidateChanges(source, updated, operation, changes);

            if (error != null)
                return new Result<FileEditResult>.Failure($"Change {number} {error}");

            var step = DescribeStep(source.Path, operation, methods, changes.Count, number);
            steps.Add(step);
            source = updated;
        }

        if (source.Text == request.File.Text)
            return new Result<FileEditResult>.Failure("No change to this file.");

        var check = !source.Basic && RequiresCheck(request);

        if (check && source.SyntaxError != null)
            return new Result<FileEditResult>.Failure($"Invalid C# edit. {source.SyntaxError}");

        var result = new FileEditResult { Text = source.Text, Steps = steps, Check = check };

        return new Result<FileEditResult>.Success(result);
    }

    private IndependentReplacementsResult? TryPlanIndependentPrefix(PlanFileRequest request, EditSource source)
    {
        if (request.Operations.Count < MinimumBatch)
            return null;

        var seen = new HashSet<MethodTarget>();
        var changes = new List<TextChange>();
        var steps = new List<EditStep>();

        foreach (var operation in request.Operations)
        {
            if (!CanBatch(source, operation))
                break;

            var selected = SelectMethods(source, operation, request.FileIndex);

            if (selected is not Result<MethodTarget[]>.Success { Value: var methods })
                break;

            if (methods is not [var method] || !seen.Add(method))
                break;

            var planned = ReplaceText(source, operation, request.FileIndex, method);

            if (planned is not Result<List<TextChange>>.Success { Value: var replacements })
                break;

            changes.AddRange(replacements);
            var number = request.PreviousSteps + steps.Count + 1;
            var step = DescribeStep(source.Path, operation, methods, replacements.Count, number);
            steps.Add(step);
        }

        if (steps.Count < MinimumBatch)
            return null;

        // A changed token role or boundary requires ordered replay for the original diagnostic
        var ordered = changes
            .OrderBy(change => change.Span.Start)
            .ToList();
        var updated = source.WithChanges(ordered);

        if (ValidateMethods(source, updated, ordered) != null || !source.PreservesTokens(updated.Root, ordered))
            return null;

        return new IndependentReplacementsResult { Updated = updated, Steps = steps };
    }

    private bool CanBatch(EditSource source, EditOperation operation)
    {
        if (operation.Option != "--replace" || operation.Selector == null || operation.Pattern)
            return false;

        // An earlier edit can change which line ending later operands inherit
        var multiline = operation.Values.Any(value => value
            .AsSpan()
            .ContainsAny(LineBreaks));

        if (multiline)
            return false;

        var original = source.TokenKind(operation.Values[0]);

        return original != null && original == source.TokenKind(operation.Values[1]);
    }

    private Result<MethodTarget[]> SelectMethods(EditSource source, EditOperation operation, int index)
    {
        var selector = operation.Selector;

        if (selector == null)
            return new Result<MethodTarget[]>.Success([]);

        var directivesUnsupported = source.Basic || source.Conditional || operation.Extraction;

        if (!operation.Comment && source.Directives.Count != 0 && directivesUnsupported)
            return new Result<MethodTarget[]>.Failure("Cannot safely edit with preprocessor directives.");

        if (!operation.Comment && source.SyntaxError != null)
            return new Result<MethodTarget[]>.Failure($"syntax error: {source.SyntaxError}");

        if (operation.Pattern && operation.Option == "--body")
            return new Result<MethodTarget[]>.Failure("Could not find exact method for --body.");

        var matches = source.FindMethods(selector, operation.Pattern);

        if (matches is not Result<MethodTarget[]>.Success { Value: var targets })
            return matches;

        var expected = operation.ExpectedMethods(index);

        if (expected != null && expected != targets.Length)
            return new Result<MethodTarget[]>.Failure($"Expected {expected} methods for '{selector}' but found {targets.Length}.");

        if (!operation.Comment && targets.Any(method => method.Body == null))
            return new Result<MethodTarget[]>.Failure($"Method '{selector}' has no body.");

        return matches;
    }

    private Result<List<TextChange>> Replacements(
        EditSource source,
        EditOperation operation,
        MethodTarget[] methods,
        PlanFileRequest request,
        EditCompilation bindings)
    {
        if (operation.Member)
            return AddMembers(source, operation);

        if (methods.Length == 0)
            return ReplaceText(source, operation, request.FileIndex, null);

        var needsBinding = operation.Local && !source.Basic;

        if (needsBinding && !ValidIdentifier(operation.Values[^1]))
            return MethodFailure(operation, methods[0], "Expected a valid C# identifier.");

        var model = needsBinding ? bindings.Bind(source, request.Sources, references ?? [], request.InMemory) : null;
        var changes = new List<TextChange>();

        foreach (var method in methods)
        {
            var planned = operation.Option switch
            {
                "--body" => ReplaceBody(method, source, operation.Values[1]),
                _ when operation.Local => ChangeLocal(method, source, operation, model),
                _ => ReplaceText(source, operation, request.FileIndex, method)
            };

            if (planned is not Result<List<TextChange>>.Success { Value: var replacements })
            {
                var failure = planned.PropagateFailure<List<TextChange>>();

                return MethodFailure(operation, method, failure.Error);
            }

            changes.AddRange(replacements);
        }

        return new Result<List<TextChange>>.Success(changes);
    }

    private bool ValidIdentifier(string name)
    {
        return SyntaxFacts.IsValidIdentifier(name) && SyntaxFacts.GetKeywordKind(name) == SyntaxKind.None;
    }

    private Result<List<TextChange>> MethodFailure(EditOperation operation, MethodTarget method, string error)
    {
        var prefix = operation.Local ? $"{operation.Option} in '{operation.Selector}' " : "";

        return new Result<List<TextChange>>.Failure($"{prefix}{error} {method.Name}:{method.Line}");
    }

    private Result<List<TextChange>> AddMembers(EditSource source, EditOperation operation)
    {
        if (source.Directives.Count != 0 || source.SyntaxError != null)
            return new Result<List<TextChange>>.Failure("Expected valid syntax without preprocessor directives.");

        if (operation.Option is "--inject" or "--add-dependency")
            return source.InsertDependency(operation.Values[0], operation.Position);

        var type = source.SingleClass();

        if (type == null)
            return new Result<List<TextChange>>.Failure("Expected one nonpartial class.");

        var method = operation.Option == "--add-method";
        var proposed = new HashSet<string>(source.Basic ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        var declarations = new List<string>();

        for (var index = 0; index < operation.Values.Count; index++)
        {
            var value = operation.Values[index];
            var parsed = method ? source.ParseMethod(value) : source.ParseProperty(value);

            if (parsed is not Result<MemberDeclaration>.Success { Value: var declaration })
                return parsed.PropagateFailure<List<TextChange>>();

            var name = declaration.Name;

            if (source.InUse(name) || !proposed.Add(name))
                return new Result<List<TextChange>>.Failure($"'{name}' is already used. Add a method before inserting calls to it.");

            declarations.Add(declaration.Text);
        }

        return source.AppendMembers(type, declarations, method);
    }

    private Result<List<TextChange>> ReplaceBody(MethodTarget method, EditSource source, string value)
    {
        if (method.Body is not TextSpan span || string.IsNullOrWhiteSpace(value))
            return new Result<List<TextChange>>.Failure("requires a nonblank method body.");

        if (source.MultilineData(value))
            return new Result<List<TextChange>>.Failure("cannot indent multiline data. Use --replace.");

        if (method.Expression && SyntaxFactory.ParseExpression(value).ContainsDiagnostics)
            return new Result<List<TextChange>>.Failure("requires one expression.");

        if (!source.Basic && !method.Expression && (value
            .TrimStart()
            .StartsWith('{') || SyntaxFactory.ParseStatement("{" + value + "}").ContainsDiagnostics))
            return new Result<List<TextChange>>.Failure("requires valid statements without outer braces.");

        var old = source.Text[span.Start..span.End];
        var replacement = value
            .Trim()
            .ReplaceLineEndings(source.Newline);

        if (!method.Expression && !old.Contains(source.Newline) && !replacement.Contains(source.Newline))
            replacement = " " + replacement + " ";

        if (!method.Expression && (old.Contains(source.Newline) || replacement.Contains(source.Newline)))
        {
            var indent = source.Indent(span.End);
            var bodyIndent = source.BodyIndent(span, old, indent);
            var block = source.Block(value, bodyIndent);
            var start = source.Basic ? source.Line(span.Start).End : span.Start;
            span = TextSpan.FromBounds(start, span.End);
            replacement = source.Newline + block + source.Newline + indent;
        }

        var change = new TextChange(span, replacement);

        return new Result<List<TextChange>>.Success([change]);
    }

    private Result<List<TextChange>> ChangeLocal(
        MethodTarget method,
        EditSource source,
        EditOperation op,
        SemanticModel? model)
    {
        var name = op.Values[^1];

        if (source.Basic && (op.Pattern || op.Option == "--extract-lines"))
            return new Result<List<TextChange>>.Failure("This operation requires C#.");

        if (source is VisualBasicEditSource basic && method.Node is VB.MethodBlockSyntax block)
        {
            return op.Option == "--extract"
                ? basic.ExtractCalculation(block, name)
                : basic.RenameLocal(block, op.Values[0], name);
        }

        if (source is not CSharpEditSource csharp || method.Node is not MethodDeclarationSyntax declaration)
            return new Result<List<TextChange>>.Failure("Expected a method declaration.");

        if (model == null)
            return new Result<List<TextChange>>.Failure("Cannot bind local with conditional compilation.");

        var error = model
            .GetDiagnostics(declaration.Span)
            .FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error);

        if (error != null)
            return new Result<List<TextChange>>.Failure($"compiler errors in {method.Name}: {error}");

        if (op.Option == "--rename")
            return csharp.RenameLocal(declaration, model, op.Values[0], name);

        if (source.Root
            .DescendantTokens()
            .Any(t => t.ValueText == name))
            return new Result<List<TextChange>>.Failure("Choose an unused method name.");

        if (op.Option != "--extract-lines")
            return csharp.ExtractCalculation(declaration, name);

        var ends = op.Values[0].Split('-');

        if (ends.Length != 2 || !int.TryParse(ends[0], out var start) || !int.TryParse(ends[1], out var end))
            return new Result<List<TextChange>>.Failure("Choose a valid line range.");

        return csharp.ExtractStatements(declaration, model, start, end, name);
    }

    private Result<List<TextChange>> ReplaceText(EditSource source, EditOperation operation, int fileIndex, MethodTarget? method)
    {
        var value = operation.Values[^1].ReplaceLineEndings(source.Newline);
        var scope = method?.Node ?? source.Root;
        var range = operation.Comment ? scope.FullSpan : method?.Body ?? scope.FullSpan;
        var expected = operation.ExpectedMatches(fileIndex) ?? 1;
        var found = FindMatches(source, operation, expected, scope, range);

        if (found is not Result<List<TextSpan>>.Success { Value: var matches })
            return found.PropagateFailure<List<TextChange>>();

        if (operation.Option is "--before" or "--after")
            return source.InsertAtLine(range, matches[0], value, operation.Option == "--before");

        if (operation.Option == "--between")
            return ReplaceSection(source, operation, scope, range, matches[0], value);

        var changes = new List<TextChange>();

        foreach (var match in matches)
        {
            var replacement = value;

            if (method != null && !operation.Comment && value.Contains(source.Newline))
                replacement = source.Rebase(match, value);

            var change = new TextChange(match, replacement);
            changes.Add(change);
        }

        return new Result<List<TextChange>>.Success(changes);
    }

    private Result<List<TextSpan>> FindMatches(
        EditSource source,
        EditOperation operation,
        int count,
        SyntaxNode scope,
        TextSpan range,
        bool endAnchor = false)
    {
        var literal = operation.Values[endAnchor ? 1 : 0].ReplaceLineEndings(source.Newline);
        var anchor = endAnchor ? "end anchor" : "anchor";

        if (string.IsNullOrWhiteSpace(literal))
            return new Result<List<TextSpan>>.Failure($"requires a nonblank {anchor}. Use nearby code.");

        var matches = new List<TextSpan>();
        var found = false;
        var keepComment = PreservesTrailingComment(operation);

        foreach (var match in source.Occurrences(literal, range))
        {
            found = true;

            if (!Allowed(source, scope, match, operation, keepComment))
                continue;

            if (matches.Count > 0 && matches[^1].OverlapsWith(match))
                return new Result<List<TextSpan>>.Failure($"matched {anchor} more than once with overlapping matches.");

            matches.Add(match);
        }

        var total = operation.Option == "--replace-total";

        if (total || matches.Count == count)
            return new Result<List<TextSpan>>.Success(matches);

        if (matches.Count > count)
        {
            var first = source.Position(matches[count - 1].Start);
            var second = source.Position(matches[count].Start);
            var hint = operation.Option switch
            {
                "--before" => "Include following text",
                "--after" => "Include preceding text",
                "--between" => endAnchor ? "Include following text" : "Include preceding text",
                _ => "Keep surrounding code in the replacement"
            };
            var reason = count > 1 ? $"more than {count} matches" : endAnchor ? "end anchor more than once" : "more than once";

            return new Result<List<TextSpan>>.Failure($"matched {reason} at {first}, {second}. {hint}.");
        }

        if (count > 1)
            return new Result<List<TextSpan>>.Failure($"expected {count} but found {matches.Count}.");

        if (found)
            return new Result<List<TextSpan>>.Failure("found no code match. Check whole literals, comments or string content. Use --replace-comment or include quotes in both arguments.");

        var scopeHint = operation.Selector == null ? "" : " --in excludes the signature.";
        var message = endAnchor ? "found no exact end anchor." : "found no exact match." + scopeHint;

        return new Result<List<TextSpan>>.Failure(message);
    }

    private bool PreservesTrailingComment(EditOperation operation)
    {
        if (operation.Option is not ("--replace" or "--replace-total"))
            return true;

        var anchor = operation.Values[0];
        var replacement = operation.Values[1];

        return replacement.StartsWith(anchor + "\n", StringComparison.Ordinal)
            || replacement.StartsWith(anchor + "\r", StringComparison.Ordinal);
    }

    private bool Allowed(
        EditSource source,
        SyntaxNode scope,
        TextSpan match,
        EditOperation operation,
        bool keepComment)
    {
        if (operation.Comment)
        {
            var comment = scope.FindTrivia(match.Start);

            return source.IsComment(comment) && comment.FullSpan.Contains(match);
        }

        if (operation.Selector == null)
            return true;

        var allowCommentAnchor = operation.Option == "--between";

        return source.IsCode(scope, match, allowCommentAnchor, keepComment);
    }

    private Result<List<TextChange>> ReplaceSection(
        EditSource source,
        EditOperation operation,
        SyntaxNode scope,
        TextSpan range,
        TextSpan left,
        string value)
    {
        var found = FindMatches(source, operation, 1, scope, range, endAnchor: true);

        if (found is not Result<List<TextSpan>>.Success { Value: var right })
            return found.PropagateFailure<List<TextChange>>();

        if (left.OverlapsWith(right[0]) || left.End > right[0].Start)
            return new Result<List<TextChange>>.Failure("requires ordered, non-overlapping anchors.");

        var leftText = source.Text[left.Start..left.End];

        if (operation.Selector != null && (leftText.StartsWith("//") || leftText.StartsWith('\''))
            && !value.Contains(source.Newline))
            return new Result<List<TextChange>>.Failure("would hide the end anchor inside a comment.");

        var span = TextSpan.FromBounds(left.End, right[0].Start);
        var change = new TextChange(span, value);

        return new Result<List<TextChange>>.Success([change]);
    }

    private string? ValidateChanges(
        EditSource before,
        EditSource after,
        EditOperation operation,
        List<TextChange> changes)
    {
        var scoped = operation.Selector != null;

        if (scoped && !operation.Comment)
        {
            var ordered = changes
                .OrderBy(change => change.Span.Start)
                .ToList();

            return ValidateMethods(before, after, ordered, operation.Extraction);
        }

        if ((scoped || !before.Basic) && !before.Directives.SequenceEqual(after.Directives))
            return DirectiveChange;

        if (operation.Comment)
            return before.ValidateComments(after);

        return operation.Member ? after.SyntaxError : null;
    }

    private string? ValidateMethods(
        EditSource before,
        EditSource after,
        List<TextChange> orderedChanges,
        bool extraction = false)
    {
        if (!before.Directives.SequenceEqual(after.Directives))
            return DirectiveChange;

        if (after.SyntaxError != null)
            return $"syntax error: {after.SyntaxError}";

        if (extraction)
            return null;

        return before.PreservesMethods(after, orderedChanges) ? null : "crosses a method boundary.";
    }

    private EditStep DescribeStep(
        string path,
        EditOperation operation,
        MethodTarget[] methods,
        int replacements,
        int number)
    {
        var count = operation.Option switch
        {
            "--properties" => operation.Values.Count,
            _ when operation.Member => 1,
            _ when operation.Local => methods.Length,
            _ => replacements
        };

        var matches = operation.Pattern
            ? Array.ConvertAll(methods, method => new MethodMatch { Name = method.Name, Line = method.Line })
            : Array.Empty<MethodMatch>();

        return new EditStep
        {
            Path = path,
            Operation = operation,
            Number = number,
            Count = count,
            Methods = matches
        };
    }

    private bool RequiresCheck(PlanFileRequest request)
    {
        if (request.Check || request.Operations.Any(operation => operation.Option is "--rename" or "--extract-lines"))
            return true;

        var editsCode = request.Operations.Any(operation => !operation.Comment);

        return editsCode && ProjectScope.Find(request.File.Path) != null;
    }

    private Result<FileEditResult> ChangeFailure<T>(int number, Result<T> result) where T : notnull
    {
        var failure = result.PropagateFailure<FileEditResult>();

        return new Result<FileEditResult>.Failure($"Change {number} {failure.Error}");
    }

    private Result<EditingPlan> FileFailure(List<EditingGroup> groups, EditingGroup group, string key, Result<FileEditResult> edited)
    {
        var failure = edited.PropagateFailure<EditingPlan>();
        var number = groups.IndexOf(group) + 1;
        var prefix = groups.Count > 1 ? $"Group {number}. " : "";

        return new Result<EditingPlan>.Failure($"'{key}': {prefix}{failure.Error}");
    }

    private Result<IReadOnlyDictionary<int, int>> CheckTotals(
        List<EditOperation> operations,
        List<EditStep> steps)
    {
        Dictionary<int, int>? totals = null;

        for (var index = 0; index < operations.Count; index++)
        {
            var operation = operations[index];

            if (operation.Option != "--replace-total")
                continue;

            var number = index + 1;
            var count = operation.Counts.FirstOrDefault();
            var actual = CountReplacements(steps, operation);

            if (count > 0 && count != actual)
                return new Result<IReadOnlyDictionary<int, int>>.Failure($"Change {number} expected {count} but found {actual}.");

            if (actual == 0)
                return new Result<IReadOnlyDictionary<int, int>>.Failure($"Change {number} found no exact match.");

            totals ??= [];
            totals.Add(number, actual);
        }

        if (totals == null)
            return new Result<IReadOnlyDictionary<int, int>>.Success(ReadOnlyDictionary<int, int>.Empty);

        return new Result<IReadOnlyDictionary<int, int>>.Success(totals);
    }

    private int CountReplacements(List<EditStep> steps, EditOperation operation)
    {
        var count = 0;

        foreach (var step in steps)
        {
            if (step.Operation == operation)
                count = checked(count + step.Count);
        }

        return count;
    }
}
