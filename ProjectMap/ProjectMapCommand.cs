using System.Xml;

namespace EditBear.ProjectMap;

internal class ProjectMapCommand
{
    public int Run(List<string> arguments)
    {
        var root = arguments.Count == 2 ? arguments[1] : ".";
        if (arguments.Count > 2 || !Directory.Exists(root))
        {
            Console.Error.WriteLine("Usage: map [directory]");
            return 1;
        }

        try
        {
            var projects = new InspectProjectsUseCase().Execute(new DirectoryInfo(root));
            foreach (var line in projects)
            {
                Console.WriteLine(line);
            }

            Console.WriteLine($"Projects: {projects.Count} (declared references only)");
            return 0;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or XmlException)
        {
            Console.Error.WriteLine($"Project inspection failed. {error.Message}");
            return 1;
        }
    }
}
