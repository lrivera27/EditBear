namespace EditBear.Tests.Shared;

public class CombinedInput : ICombinedRequest<string, int, CombinedInput>
{
    public required string Name { get; set; }
    public int Count { get; set; }

    public static CombinedInput From(string name, int count)
    {
        return new CombinedInput { Name = name, Count = count };
    }
}
