using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.Movement;

public class VerifyCallerUpdatesRequest : ICombinedRequest<PlanCallerUpdatesResult, BindCallerProjectResult, VerifyCallerUpdatesRequest>
{
    public required PlanCallerUpdatesResult Updates { get; set; }
    public required CSharpCompilation Original { get; set; }
    public required IMethodSymbol Method { get; set; }

    public static VerifyCallerUpdatesRequest From(PlanCallerUpdatesResult updates, BindCallerProjectResult project) =>
        new VerifyCallerUpdatesRequest { Updates = updates, Original = project.Compilation, Method = project.Method };
}
