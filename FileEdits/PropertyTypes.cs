namespace EditBear.FileEdits;

internal static class PropertyTypes
{
    internal static IReadOnlyDictionary<string, string> VisualBasicTypes { get; } = new Dictionary<string, string>()
    {
        ["bool"] = "Boolean", ["byte"] = "Byte", ["sbyte"] = "SByte", ["char"] = "Char",
        ["short"] = "Short", ["ushort"] = "UShort", ["int"] = "Integer", ["uint"] = "UInteger",
        ["long"] = "Long", ["ulong"] = "ULong", ["float"] = "Single", ["double"] = "Double",
        ["decimal"] = "Decimal", ["string"] = "String", ["object"] = "Object",
    };
}
