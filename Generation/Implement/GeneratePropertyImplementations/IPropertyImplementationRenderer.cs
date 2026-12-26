namespace EditBear.Generation;

public interface IPropertyImplementationRenderer
{
    string Render(ReadPropertyContractResult contract, string name, bool includeConstructor);
}
