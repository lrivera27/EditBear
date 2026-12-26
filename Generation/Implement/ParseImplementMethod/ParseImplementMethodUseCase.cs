using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Generation;

public class ParseImplementMethodUseCase : IUseCase<List<string>, ParseImplementMethodResult>
{
    public Result<ParseImplementMethodResult> Execute(List<string> arguments)
    {
        // Require the two paths, method selector and statement text
        if (arguments is not [var contractPath, var targetPath, "--method", var selector, "--body", var body])
        {
            return new Result<ParseImplementMethodResult>.Failure(
                "Usage: implement Interface.cs Class.cs --method Name --body statements --preview|--apply");
        }

        // Parse the statements in the same block context as the generated method
        if (string.IsNullOrWhiteSpace(body))
            return new Result<ParseImplementMethodResult>.Failure("Expected nonblank statements.");

        var statements = SyntaxFactory.ParseStatement("{\n" + body + "\n}");
        var invalidSyntax = statements.ContainsDiagnostics || statements.ContainsDirectives;
        var emptyBlock = statements is not BlockSyntax { Statements.Count: > 0 };

        if (invalidSyntax || emptyBlock)
            return new Result<ParseImplementMethodResult>.Failure("Expected valid statements.");

        // Keep the body separate from the inputs needed for method lookup
        var selection = new ResolveImplementationMethodRequest
        {
            ContractPath = contractPath,
            TargetPath = targetPath,
            Selector = selector
        };
        var result = new ParseImplementMethodResult { Selection = selection, Body = body };

        return new Result<ParseImplementMethodResult>.Success(result);
    }
}
