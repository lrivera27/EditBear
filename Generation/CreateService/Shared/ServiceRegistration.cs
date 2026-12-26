using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Generation;

public class ServiceRegistration
{
    public required string Lifetime { get; set; }
    public required string Implementation { get; set; }
    public required string Service { get; set; }
    public required ExpressionStatementSyntax Statement { get; set; }
    public required string Receiver { get; set; }
    public INamedTypeSymbol? ConsumerType { get; set; }
}
