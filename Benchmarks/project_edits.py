"""One mixed project task, with an independent source oracle for both workflows."""

TASK = """Identify the project dependency direction and report it briefly. In this checkout:
1. Rename StockService.ReadStock(int) to FetchStock, including its interface and every call.
   At calls only, change literal 25 to 50. Preserve comments and other arguments.
2. In Shipping, inject IClock as the last constructor parameter clock on Dispatch.
   Store it in a private readonly _clock field and forward the existing clock parameter at every new Dispatch.
3. In Models, append public int Rank { get; set; } to Stock and StockDto. Map it both ways in Mapper.cs.
   Create sibling IStock.cs from Stock's public properties (including Rank) and have Stock implement it.
4. In Legacy/Cost.vb Total, rename the local fee to baseFee and move the calculation into a new
   Private Function Calculate with the same parameter and return type. Delegate Total to it.
Keep all other code and comments intact. Finish with dotnet build --no-restore --nologo.
Combine edits and build in one shell call where possible. Keep the answer brief.
"""


def seed(directory, project):
    reference = '<ItemGroup><ProjectReference Include="Legacy/Legacy.vbproj" /></ItemGroup>'
    (directory / "Inventory.csproj").write_text(project.replace("</Project>", reference + "</Project>"))
    for name in ("Inventory", "Shipping", "Models", "Legacy"):
        (directory / name).mkdir()
    (directory / "Legacy/Legacy.vbproj").write_text(project)
    expected = {}

    def add(path, before, after):
        if before:
            (directory / path).write_text(before + "\n")
        expected[path] = after

    for name, declaration in {
        "IStockService": "public interface IStockService { int ReadStock(int id); }",
        "StockService": "public class StockService : IStockService { public int ReadStock(int id) => id; }",
    }.items():
        code = "namespace Inventory;\n" + declaration
        add(f"Inventory/{name}.cs", code, code.replace("ReadStock", "FetchStock"))
    for index in range(12):
        receiver = "IStockService" if index % 2 else "StockService"
        code = (f"namespace Inventory;\npublic class Reader{index}\n{{\n    // service.ReadStock(25)\n"
                f"    public int Read({receiver} service, int id) => service.ReadStock(25) + service.ReadStock(id);\n}}")
        add(f"Inventory/Reader{index}.cs", code, code.replace("=> service.ReadStock(25) + service.ReadStock(id)",
                                                            "=> service.FetchStock(50) + service.FetchStock(id)"))
        code = (f"namespace Shipping;\npublic class Factory{index} {{ public Dispatch Create(IClock clock) "
                f"=> new Dispatch({index}); }}")
        add(f"Shipping/Factory{index}.cs", code, code.replace(f"({index})", f"({index}, clock)"))
    clock = "namespace Shipping; public interface IClock {}"
    add("Shipping/IClock.cs", clock, clock)
    code = "namespace Shipping;\npublic class Dispatch\n{\n    public Dispatch(int id) { }\n}"
    add("Shipping/Dispatch.cs", code, code.replace("public Dispatch(int id) { }",
        "private readonly IClock _clock; public Dispatch(int id, IClock clock) { _clock = clock; }"))
    for name in ("Stock", "StockDto"):
        code = f"namespace Models;\npublic class {name}\n{{\n    public int Id {{ get; set; }}\n}}"
        updated = code[:-1] + "    public int Rank { get; set; }\n}"
        if name == "Stock":
            updated = updated.replace("class Stock", "class Stock : IStock")
        add(f"Models/{name}.cs", code, updated)
    add("Models/IStock.cs", "", "namespace Models; public interface IStock { int Id { get; set; } int Rank { get; set; } }")
    code = """namespace Models;
public class Mapper
{
    public StockDto ToDto(Stock item) => new StockDto { Id = item.Id };
    public Stock FromDto(StockDto item) => new Stock { Id = item.Id };
}"""
    add("Models/Mapper.cs", code, code.replace("Id = item.Id", "Id = item.Id, Rank = item.Rank"))
    code = """Public Module Cost
    Public Function Total(x As Integer) As Integer
        Dim fee = x + 1
        Dim sum = fee * 3
        Return sum + fee
    End Function
End Module"""
    add("Legacy/Cost.vb", code, code.replace("fee", "baseFee").replace("        Dim baseFee",
        "        Return Calculate(x)\n    End Function\n    Private Function Calculate(x As Integer) As Integer\n        Dim baseFee"))
    return expected


def check(directory, expected):
    sources = {file.relative_to(directory).as_posix() for folder in ("Inventory", "Shipping", "Models", "Legacy")
               for file in (directory / folder).glob("*") if file.suffix in (".cs", ".vb")}
    if sources != expected.keys():
        raise RuntimeError(f"Unexpected source set: {sources ^ expected.keys()}")
    for name, wanted in expected.items():
        actual = (directory / name).read_text(encoding="utf-8-sig")
        if "".join(actual.split()) != "".join(wanted.split()):
            raise RuntimeError(f"Unexpected change in {name}:\n{actual[:600]}")
