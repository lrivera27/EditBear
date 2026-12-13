"""Synthetic C# and VB.NET sources for measuring edits across both languages."""

SIGNATURE_TASK = """Append a required bool includePending parameter to StockService.ReadStock(int)
and its interface in this C# project. Pass false as the new positional argument
at every call. Preserve bodies, comments, formatting and other code. Finish by
running dotnet build --no-restore --nologo. Keep your final response brief.
"""


def seed_signature(directory, project):
    (directory / "Inventory.csproj").write_text(project)
    folder = directory / "Inventory"
    folder.mkdir()
    files = {
        "IStockService": "public interface IStockService { int ReadStock(int id); }",
        "StockService": "public class StockService : IStockService { public int ReadStock(int id) => id; }",
    }
    for index in range(14):
        receiver = "IStockService" if index % 2 else "StockService"
        argument = "id" if index % 3 else str(index)
        files[f"Reader{index}"] = (
            f"public class Reader{index}\n{{\n    // Example: service.ReadStock(5)\n"
            f"    public int Read({receiver} service, int id) => service.ReadStock({argument});\n}}"
        )
    expected = {}
    for name, declaration in files.items():
        path = f"Inventory/{name}.cs"
        text = f"namespace Inventory;\n\n{declaration}\n"
        (directory / path).write_text(text)
        expected[path] = (text.replace("ReadStock(int id)", "ReadStock(int id, bool includePending)")
                          if "Service" in name else text.replace(");", ", false);"))
    return expected


CALL_SITES = {"Current/Limit1.cs", "Current/Limit4.cs", "Legacy/Limit2.vb", "Legacy/Limit3.vb"}
CALLERS_TASK = """Find every C# and VB.NET call to Math.Min(value, 25) in the current
project and change the limit to 80. Keep everything else unchanged including
comments and string literals. Finish by running dotnet build --no-restore --nologo.
Keep your final response brief.
"""

OVERLOADS_TASK = """In Current/Limit1.cs through Current/Limit4.cs and Legacy/Limit1.vb through
Legacy/Limit4.vb, change 25 to 80 only in the Upper overload taking int (Integer
in VB). The long overload has identical logic and must stay unchanged. Preserve
everything else. Finish by running dotnet build --no-restore --nologo.
Keep your final response brief.
"""

TASK = """In the current directory, edit the four files Current/Limit1.cs through
Current/Limit4.cs and the four files Legacy/Limit1.vb through Legacy/Limit4.vb.
In every file change Math.Min(value, 25) to Math.Min(value, 80) and
Math.Max(value, 1) to Math.Max(value, 3). Preserve everything else, including
comments and unrelated constants. Only edit those eight files. Finish by running
dotnet build --no-restore --nologo. Keep your final response brief.
"""

BETWEEN_TASK = """In Current/Limit1.cs through Current/Limit4.cs and Legacy/Limit1.vb through
Legacy/Limit4.vb, simplify Upper to return Math.Min(Math.Max(value, 3), OriginalCap).
Each file currently passes a different multiline expression as the first argument
of Math.Min, with OriginalCap as the second. Replace the entire first argument.
Keep Lower, the comments and everything else unchanged. Only edit those eight
files. Finish by running dotnet build --no-restore --nologo. Keep your final response brief.
"""

MEMBERS_TASK = """In Current/Limit1.cs through Current/Limit4.cs and Legacy/Limit1.vb through
Legacy/Limit4.vb, change 25 to 80 only in the Upper method. Lower has an identical
expression and must stay unchanged. Append public read/write auto-properties to
each class in this order: Id (int/Integer), Name (string/String, initialized to
string.Empty/String.Empty), Total (decimal/Decimal). Match the existing indentation.
Keep everything else unchanged. Only edit those eight files. Finish by running
dotnet build --no-restore --nologo. Keep your final response brief.
"""

NEXT_TASK = """In Current/Limit1.cs through Current/Limit4.cs change only Math.Min(value, 25)
to Math.Min(value, 80). In Legacy/Limit1.vb through Legacy/Limit4.vb change only
Math.Max(value, 1) to Math.Max(value, 3). Both expressions exist in every file.
Preserve everything else including the other expression in each file. Only edit
those eight files. Finish by running dotnet build --no-restore --nologo.
Keep your final response brief.
"""

CS = """using System;

public class CurrentLimit{index}
{{
    // Historical range 1 to 25
    public const int OriginalCap = 25;
    public int Upper(int value) => Math.Min(value, 25);
    public int Lower(int value) => Math.Max(value, 1);
}}
"""

VB = """Public Class LegacyLimit{index}
    ' Historical range 1 to 25
    Public Const OriginalCap As Integer = 25
    Public Function Upper(value As Integer) As Integer
        Return Math.Min(value, 25)
    End Function
    Public Function Lower(value As Integer) As Integer
        Return Math.Max(value, 1)
    End Function
End Class
"""


def seed_overloads(directory, project):
    expected = seed(directory, project, counted=True)
    for path in expected:
        file = directory / path
        source = file.read_text().replace("public class", "public partial class").replace("Public Class", "Partial Public Class")
        file.write_text(source)
        expected[path] = source.replace("value, 25", "value, 80", 1)
    return expected


def seed(directory, project, counted=False, separate=False, between=False, members=False, callers=False):
    project = project.replace("<PropertyGroup>", "<PropertyGroup><BuildInParallel>false</BuildInParallel>")
    bindings = directory / "Bindings"
    bindings.mkdir()
    vb_items = '<ItemGroup><Compile Include="../Legacy/*.vb" /></ItemGroup>'
    cs_items = '<ItemGroup><ProjectReference Include="Bindings/Legacy.vbproj" /></ItemGroup>'
    (bindings / "Legacy.vbproj").write_text(project.replace("</Project>", vb_items + "</Project>"))
    (directory / "Inventory.csproj").write_text(project.replace("</Project>", cs_items + "</Project>"))
    expected = {}
    for folder, extension, template in [("Current", "cs", CS), ("Legacy", "vb", VB)]:
        (directory / folder).mkdir()
        for index in range(1, 5):
            path = f"{folder}/Limit{index}.{extension}"
            source = template.format(index=index)
            if callers:
                if path not in CALL_SITES:
                    source = source.replace("Math.Min(value, 25)", "value")
                    example = ('public const string Example = "Math.Min(value, 25)";' if extension == "cs"
                               else 'Public Const Example As String = "Math.Min(value, 25)"')
                    source = source.replace("Historical range 1 to 25", f"Math.Min(value, 25)\n    {example}")
                (directory / path).write_text(source, encoding="utf-8")
                expected[path] = source.replace("value, 25", "value, 80") if path in CALL_SITES else source
                continue
            if members:
                source = source.replace("Math.Max(value, 1)", "Math.Min(value, 25)")
                (directory / path).write_text(source, encoding="utf-8")
                properties = (
                    "    public int Id { get; set; }\n    public string Name { get; set; } = string.Empty;\n"
                    "    public decimal Total { get; set; }\n}\n" if extension == "cs" else
                    "    Public Property Id As Integer\n    Public Property Name As String = String.Empty\n"
                    "    Public Property Total As Decimal\nEnd Class\n"
                )
                end = "}\n" if extension == "cs" else "End Class\n"
                expected[path] = source.removesuffix(end).replace("value, 25", "value, 80", 1) + properties
                continue
            if between:
                first = f"Math.Max(\n            value - {index},\n            Math.Max(1, {index + 1}))"
                old = source.replace("value, 25", f"{first}, OriginalCap")
                (directory / path).write_text(old, encoding="utf-8")
                expected[path] = source.replace("value, 25", "Math.Max(value, 3), OriginalCap")
                continue
            if counted:
                # Add a second overload of each method, with the same expressions.
                start = "    public int Upper" if extension == "cs" else "    Public Function Upper"
                end = "}\n" if extension == "cs" else "End Class\n"
                methods = source[source.index(start):-len(end)]
                overloads = methods.replace("int", "long") if extension == "cs" else methods.replace("Integer", "Long")
                source = source.removesuffix(end) + overloads + end
            (directory / path).write_text(source, encoding="utf-8")
            if not separate or extension == "cs":
                source = source.replace("Math.Min(value, 25)", "Math.Min(value, 80)")
            if not separate or extension == "vb":
                source = source.replace("Math.Max(value, 1)", "Math.Max(value, 3)")
            expected[path] = source
    return expected
