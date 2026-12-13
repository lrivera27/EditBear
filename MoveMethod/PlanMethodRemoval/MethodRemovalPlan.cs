using EditBear.FileEdits;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.MoveMethod;

internal class MethodRemovalPlan
{
    public PlannedSourceEdit Edit { get; set; } = new();
    public List<MethodDeclarationSyntax> Methods { get; set; } = [];
}
