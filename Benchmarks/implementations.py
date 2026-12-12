"""A synthetic contract shared by two implementations in separate projects."""

import subprocess

TASK = """Implement Contracts/IStockItem.cs in two new files, Current/StockItem.cs
and Legacy/LegacyItem.vb. Use public, non-sealed classes StockItem and LegacyItem
in the same namespace as the interface. Use public read-only auto-properties
and one public constructor taking all values in declaration order and assigning
them unchanged. Only create those two files. Finish by running
dotnet build --no-restore --nologo. Keep your final response brief.
"""

CONTRACT = """namespace Inventory.Contracts;

public interface IStockItem
{
    long Id { get; }
    string Sku { get; }
    string Description { get; }
    int OnHand { get; }
    int Reserved { get; }
    decimal UnitPrice { get; }
    decimal Discount { get; }
    bool Taxable { get; }
    bool Active { get; }
    string Warehouse { get; }
    int ReorderPoint { get; }
    double Weight { get; }
}
"""

OUTPUTS = {"Current/StockItem.cs", "Legacy/LegacyItem.vb"}
PROBE = """using System;
using Inventory.Contracts;

Check(new StockItem(72L, "X", "Pencil", 45, 9, 2.5m, 0.3m, false, true, "East", 11, 1.2));
Check(new LegacyItem(72L, "X", "Pencil", 45, 9, 2.5m, 0.3m, false, true, "East", 11, 1.2));

static void Check(IStockItem item)
{
    var type = item.GetType();
    if (!type.IsPublic || type.IsSealed || type.GetConstructors().Length != 1
        || item.Id != 72 || item.Sku != "X" || item.Description != "Pencil"
        || item.OnHand != 45 || item.Reserved != 9 || item.UnitPrice != 2.5m
        || item.Discount != 0.3m || item.Taxable || !item.Active
        || item.Warehouse != "East" || item.ReorderPoint != 11 || item.Weight != 1.2)
    {
        throw new Exception(type.Name);
    }

    foreach (var property in typeof(IStockItem).GetProperties())
    {
        var implementation = type.GetProperty(property.Name);
        if (implementation == null || implementation.CanWrite || implementation.GetMethod?.IsPublic != true)
        {
            throw new Exception(property.Name);
        }
    }
}
"""


def snapshot(folder):
    return {path.relative_to(folder).as_posix(): path.read_bytes() for path in folder.rglob("*")
            if path.is_file() and not {"bin", "obj"}.intersection(path.relative_to(folder).parts)
            and path != folder / "EditBear.exe"}


def seed(folder, project):
    # Keep project builds in the same Windows sandbox as the invoking worker.
    project = project.replace("<PropertyGroup>", "<PropertyGroup><BuildInParallel>false</BuildInParallel>")
    for name in ("Contracts", "Current", "Legacy"):
        (folder / name).mkdir()
    (folder / "Contracts/IStockItem.cs").write_text(CONTRACT)
    (folder / "Contracts/Contracts.csproj").write_text(project)
    reference = '<ProjectReference Include="../Contracts/Contracts.csproj"/>'
    vb = project.replace("</Project>", f"<ItemGroup>{reference}</ItemGroup></Project>")
    (folder / "Legacy/Legacy.vbproj").write_text(vb)
    items = """<ItemGroup>
    <Compile Remove="Contracts/**/*.cs;Legacy/**/*.cs"/>
    <ProjectReference Include="Legacy/Legacy.vbproj"/>
  </ItemGroup>"""
    (folder / "Inventory.csproj").write_text(project.replace("</Project>", items + "</Project>"))
    return snapshot(folder)


def verify(folder, original):
    actual = snapshot(folder)
    if actual.keys() != original.keys() | OUTPUTS or not original.items() <= actual.items():
        raise RuntimeError(f"Unexpected project changes: {sorted(actual)}")
    # Supply the probe only after the timed run. Rebuild the root as a console app.
    root = folder / "Inventory.csproj"
    root.write_text(root.read_text().replace("<PropertyGroup>", "<PropertyGroup><OutputType>Exe</OutputType>"))
    (folder / "Probe.cs").write_text(PROBE)
    subprocess.run(["dotnet", "build", "--no-restore", "--nologo", "-t:Rebuild"], cwd=folder,
                   check=True, stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
    subprocess.run(["dotnet", "bin/Debug/net10.0/Inventory.dll"], cwd=folder, check=True, timeout=15)
