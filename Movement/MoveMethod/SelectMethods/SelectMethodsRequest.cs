namespace EditBear.Movement;

public class SelectMethodsRequest : ICombinedRequest<ReadClassesResult, MethodSelection, SelectMethodsRequest>
{
    public required ReadClassesResult Classes { get; set; }
    public required MethodSelection Selection { get; set; }

    public static SelectMethodsRequest From(ReadClassesResult classes, MethodSelection selection) =>
        new SelectMethodsRequest { Classes = classes, Selection = selection };
}
