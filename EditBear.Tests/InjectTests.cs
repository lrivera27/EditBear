using System.Text;
using NUnit.Framework;

namespace EditBear.Tests;

[TestFixture]
public class InjectTests
{
    private const string Service = "namespace App; class Service { public Service(int id) { Save(id); } void Save(int id) {} }";
    private const string Factory = "namespace App; class Factory { Service Create(IClock clock) => new Service(1 /* id */); }";
    private string _directory = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _directory = Directory.CreateTempSubdirectory("editbear-inject-").FullName;
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_directory, recursive: true);
    }

    private string Write(string name, string text)
    {
        var file = Path.Combine(_directory, name);
        File.WriteAllText(file, text, Encoding.Unicode);
        return file;
    }

    [TestCase("--preview", false)]
    [TestCase("--apply", true)]
    public async Task Inject_UpdatesConstructorAndTypedCallersTogether(string mode, bool apply)
    {
        var service = Write("Service.cs", Service);
        var factory = Write("Factory.cs", Factory);
        var other = Write("Other.cs", "namespace App; class Other { readonly Service _service; Other(IClock clock) { _service = new Service(2); } } // new Service(2)");
        var output = await TestCli.Run(_directory, ["inject", "Service", "IClock", "--argument", "clock", mode], 0);

        Assert.That(output, Does.Contain("constructors: 1, call sites: 2"));
        Assert.That(output.Contains("Verified 3 written files"), Is.EqualTo(apply));
        var updated = Service.Replace("public Service(int id) {", "private readonly IClock _clock; public Service(int id, IClock clock) { _clock = clock;");
        Assert.That(File.ReadAllText(service), Is.EqualTo(apply ? updated : Service));
        Assert.That(File.ReadAllText(factory), Is.EqualTo(apply ? Factory.Replace("1 /*", "1, clock /*") : Factory));
        Assert.That(File.ReadAllBytes(factory).AsSpan().StartsWith(Encoding.Unicode.GetPreamble()), Is.True);
        Assert.That(File.ReadAllText(other), Does.EndWith(apply ? "(2, clock); } } // new Service(2)" : "(2); } } // new Service(2)"));
    }

    [Test]
    public async Task Inject_CreatesConstructorAndUpdatesTwoFactoriesInItsFile()
    {
        Directory.CreateDirectory(Path.Combine(_directory, "App"));
        var service = Write("App/Service.cs", "class Service\r\n{\r\n    static Service Create(IClock source, bool flag) => flag ? new Service() : new Service();\r\n}");
        Write("Outside.cs", "class Service {}");

        var output = await TestCli.Run(_directory, ["inject", "Service", "IClock", "--argument", "source", "--root", "App", "--apply"], 0);

        Assert.That(output, Does.Contain("Verified 1 written file"));
        Assert.That(File.ReadAllText(service), Does.Contain("flag ? new Service(source) : new Service(source);")
            .And.Contain("public Service(IClock clock)\r\n    {\r\n        _clock = clock;"));
    }

    [TestCase("partial class Service { public Service(int id) {} }")]
    [TestCase("class Service { public Service(int id) {} public Service() {} }")]
    [TestCase("class Service { IClock _clock; public Service(int id) {} }")]
    [TestCase("class Service { public Service(int id = 0) {} }")]
    public async Task Inject_DoesNotChangeEarlierCallersWhenConstructorPlanningFails(string declaration)
    {
        var factory = Write("Factory.cs", Factory);
        var service = Write("Service.cs", "namespace App; " + declaration);

        await TestCli.Run(_directory, ["inject", "Service", "IClock", "--argument", "clock", "--apply"], 1);

        Assert.That(File.ReadAllText(factory), Is.EqualTo(Factory));
        Assert.That(File.ReadAllText(service), Is.EqualTo("namespace App; " + declaration));
    }

    [TestCase("class Other { Service Run() => new Service(1); }")]
    [TestCase("class Other { Service Run(object clock) => new Service(1); }")]
    [TestCase("class Other { Service Run(IClock clock) => new(1); }")]
    [TestCase("class Other { Service Run(IClock clock) => new Service(id: 1); }")]
    [TestCase("class Other { Service Run(IClock clock) => new Service(); }")]
    [TestCase("class Other { Service Run<IClock>(IClock clock) => new Service(1); }")]
    [TestCase("class Other { object Run(IClock clock) => new App.Service(1); }")]
    [TestCase("class Other { object Run(IClock clock) => () => new Service(1); }")]
    [TestCase("class Other : Service { Other() : base(1) {} }")]
    [TestCase("using S = App.Service; class Other { S Run() => new S(1); }")]
    [TestCase("static class IClock {}")]
    [TestCase("interface IClock<T> {}")]
    [TestCase("file interface IClock {}")]
    [TestCase("namespace Nested { interface IClock {} }")]
    [TestCase("class Service {}")]
    [TestCase("Return New SERVICE(1)", "Other.vb")]
    public async Task Inject_RefusesUnresolvedReferencesBeforeAnyWrite(string extra, string name = "Other.cs")
    {
        var service = Write("Service.cs", Service);
        var factory = Write("Factory.cs", Factory);
        var other = Write(name, "namespace App; " + extra);

        await TestCli.Run(_directory, ["inject", "Service", "IClock", "--argument", "clock", "--apply"], 1);

        Assert.That(File.ReadAllText(service), Is.EqualTo(Service));
        Assert.That(File.ReadAllText(factory), Is.EqualTo(Factory));
        Assert.That(File.ReadAllText(other), Is.EqualTo("namespace App; " + extra));
    }
}
