namespace EditBear.Generation;

public class ReadServiceRegistrationsResult
{
    public required Dictionary<string, ServiceRegistration> Registrations { get; set; }
    public required HashSet<string> DeclaredNames { get; set; }
    public required bool SupportsConcreteInjection { get; set; }
}
