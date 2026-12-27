using System.Text.Json.Nodes;

namespace EditBear.Editing;

public class RestoreTarget
{
    public required string PackageDirectory { get; set; }
    public required JsonObject Definitions { get; set; }
    public required JsonObject Selected { get; set; }
    public JsonObject? DirectPackages { get; set; }
    public JsonObject? DirectProjects { get; set; }
}
