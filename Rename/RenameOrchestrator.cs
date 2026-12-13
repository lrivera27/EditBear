using EditBear.FileEdits;
using EditBear.Rename.ApplyRename;
using EditBear.ResolveSymbol;

namespace EditBear.Rename;

internal class RenameOrchestrator
{
    public FileEditResult Orchestrate(RenameRequest request, out SymbolResolution? resolution)
    {
        resolution = null;
        if (!Directory.Exists(request.Directory))
        {
            return new FileEditResult { Error = "Choose an existing directory for --root." };
        }

        resolution = new ResolveSymbolUseCase().Execute(request.Selector, request.Directory, out var error);
        if (resolution == null)
        {
            return new FileEditResult { Error = error };
        }

        return new ApplyRenameUseCase().Execute(resolution, request.NewName, request.Preview);
    }
}
