using System.Text;
using EditBear.ExtractEnums;
using EditBear.FileEdits;
using NUnit.Framework;

namespace EditBear.Tests.ExtractEnums;

[TestFixture]
public class ExtractEnumsTests
{
    private const string Source = """
        using System;

        namespace EditBear.Sample;

        public class ClassDefinition
        {
            public string Text { get; set; } = "public enum Decoy { Value }";

            public enum Nested
            {
                Value,
            }
        }

        /*
        public enum Ghost
        {
            Value,
        }
        */

        /// <summary>How much of the class is visible.</summary>
        [Flags]
        public enum ClassAccessibility : byte
        {
            Internal = 1,
            Public = 2,
        }

        internal enum ClassModifier
        {
            None,
            Sealed,
        }
        """;

    private const string AccessibilitySource = """
        using System;

        namespace EditBear.Sample;

        /// <summary>How much of the class is visible.</summary>
        [Flags]
        public enum ClassAccessibility : byte
        {
            Internal = 1,
            Public = 2,
        }
        """;

    private string _directory = string.Empty;
    private string SourcePath => Path.Combine(_directory, "ClassDefinition.cs");
    private string TypesDirectory => Path.Combine(_directory, "Types");

    [SetUp]
    public void SetUp()
    {
        _directory = Directory.CreateTempSubdirectory("editbear-enums-").FullName;
        File.WriteAllText(SourcePath, Source.ReplaceLineEndings("\n") + "\n");
    }

    [TearDown]
    public void TearDown()
    {
        if (_directory.Length > 0 && Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [TestCase("\n", false)]
    [TestCase("\r\n", true)]
    public void Execute_WithTwoEnums_MovesBothAndPreservesNamespaceAndTrivia(string lineBreak, bool emitBom)
    {
        var original = Source.ReplaceLineEndings(lineBreak) + lineBreak;
        File.WriteAllText(SourcePath, original, new UTF8Encoding(emitBom));

        var result = Execute(new List<string>
        {
            "ClassAccessibility",
            "ClassModifier",
        });

        var accessibilityPath = Path.Combine(TypesDirectory, "ClassAccessibility.cs");
        var modifierPath = Path.Combine(TypesDirectory, "ClassModifier.cs");
        var remaining = File.ReadAllText(SourcePath);
        var accessibility = File.ReadAllText(accessibilityPath);
        var modifier = File.ReadAllText(modifierPath);
        var beginsWithBom = File.ReadAllBytes(SourcePath).AsSpan().StartsWith(Encoding.UTF8.GetPreamble());

        Assert.That(result.Succeeded, Is.True, () => result.Error);
        Assert.That(result.FilePaths, Is.EqualTo(new List<string> { accessibilityPath, modifierPath }));
        Assert.That(accessibility, Is.EqualTo(AccessibilitySource.ReplaceLineEndings(lineBreak) + lineBreak));
        Assert.That(modifier, Does.Contain("namespace EditBear.Sample;" + lineBreak));
        Assert.That(modifier, Does.Contain("internal enum ClassModifier"));
        Assert.That(remaining, Does.Contain("public class ClassDefinition"));
        Assert.That(remaining, Does.Contain("public enum Nested"));
        Assert.That(remaining, Does.Contain("public enum Ghost"));
        Assert.That(remaining, Does.Not.Contain("enum ClassAccessibility"));
        Assert.That(remaining, Does.Not.Contain("enum ClassModifier"));
        Assert.That(beginsWithBom, Is.EqualTo(emitBom));
    }

    [TestCase("Missing")]
    [TestCase("Nested")]
    [TestCase("Ghost")]
    [TestCase("../Outside")]
    public void Execute_WithAnUnextractableName_LeavesTheEntireBatchUntouched(string name)
    {
        var original = File.ReadAllText(SourcePath);
        var result = Execute(new List<string>
        {
            "ClassAccessibility",
            name,
        });

        Assert.That(result.Succeeded, Is.False);
        Assert.That(File.ReadAllText(SourcePath), Is.EqualTo(original));
        Assert.That(Directory.Exists(TypesDirectory), Is.False);
    }

    [Test]
    public void Execute_WithConflictingDestination_LeavesBothFilesUntouched()
    {
        var original = File.ReadAllText(SourcePath);
        var conflictingSource = "namespace EditBear.Sample; internal enum ClassModifier { Different }";
        var conflict = Path.Combine(TypesDirectory, "ClassModifier.cs");
        Directory.CreateDirectory(TypesDirectory);
        File.WriteAllText(conflict, conflictingSource);

        var result = Execute(new List<string>
        {
            "ClassAccessibility",
            "ClassModifier",
        });

        Assert.That(result.Succeeded, Is.False);
        Assert.That(File.ReadAllText(SourcePath), Is.EqualTo(original));
        Assert.That(File.ReadAllText(conflict), Is.EqualTo(conflictingSource));
        Assert.That(File.Exists(Path.Combine(TypesDirectory, "ClassAccessibility.cs")), Is.False);
    }

    [Test]
    public void Execute_WithMatchingDestination_CompletesAnInterruptedExtraction()
    {
        Directory.CreateDirectory(TypesDirectory);
        var existing = Path.Combine(TypesDirectory, "ClassAccessibility.cs");
        var existingSource = AccessibilitySource.ReplaceLineEndings("\n") + "\n";
        File.WriteAllText(existing, existingSource);

        var names = new List<string>
        {
            "ClassAccessibility",
            "ClassModifier",
        };

        var result = Execute(names);
        var remaining = File.ReadAllText(SourcePath);
        Execute(names);

        Assert.That(result.Succeeded, Is.True, () => result.Error);
        Assert.That(File.ReadAllText(existing), Is.EqualTo(existingSource));
        Assert.That(File.Exists(Path.Combine(TypesDirectory, "ClassModifier.cs")), Is.True);
        Assert.That(remaining, Does.Not.Contain("enum ClassAccessibility"));
        Assert.That(File.ReadAllText(SourcePath), Is.EqualTo(remaining));
    }

    [TestCase("namespace Example;\n#if true\npublic enum Status { Active }\n#endif\n")]
    [TestCase("namespace Example;\n/* comment\n*/ public enum Status { Active }\n")]
    [TestCase("namespace Example\n{\npublic enum Status { Active }\n}\n")]
    [TestCase("namespace Example;\nfile static class Values { public const int Default = 3; }\npublic enum Status { Active = Values.Default }\n")]
    [TestCase("namespace Example;\n/** <summary>Separated documentation.</summary> */\n\npublic enum Status { Active }\n")]
    public void Execute_WithUnsupportedContext_LeavesSourceUntouched(string source)
    {
        File.WriteAllText(SourcePath, source);
        var result = Execute(new List<string> { "Status" });

        Assert.That(result.Succeeded, Is.False);
        Assert.That(File.ReadAllText(SourcePath), Is.EqualTo(source));
        Assert.That(Directory.Exists(TypesDirectory), Is.False);
    }

    [TestCase("/** <summary>Status description.</summary> */")]
    [TestCase("/**\n * <summary>Status description.</summary>\n */")]
    public void Execute_WithBlockDocumentation_MovesItWithTheEnum(string documentation)
    {
        var source = "namespace Example;\n\n" + documentation
            + "\npublic enum Status\n{\n    Active,\n}\n\npublic class Unrelated\n{\n}\n";
        File.WriteAllText(SourcePath, source);

        var result = Execute(new List<string> { "Status" });

        Assert.That(result.Succeeded, Is.True, () => result.Error);
        Assert.That(File.ReadAllText(SourcePath), Does.Not.Contain("Status description."));
        var destination = Path.Combine(TypesDirectory, "Status.cs");
        Assert.That(File.ReadAllText(destination), Does.Contain(documentation));
    }

    [TestCase(65001)]
    [TestCase(1200)]
    [TestCase(1201)]
    [TestCase(12000)]
    [TestCase(12001)]
    public void Execute_WithInvalidBytesAfterBom_LeavesSourceBytesUntouched(int codePage)
    {
        var encoding = Encoding.GetEncoding(codePage);
        var original = new List<byte>(encoding.GetPreamble());
        original.AddRange(encoding.GetBytes("namespace Example;\n\n// malformed byte: "));
        original.Add(0xFF);
        original.AddRange(encoding.GetBytes("\n\npublic enum Status\n{\n    Active,\n}\n"));
        File.WriteAllBytes(SourcePath, original.ToArray());

        var result = Execute(new List<string> { "Status" });

        Assert.That(result.Succeeded, Is.False);
        Assert.That(File.ReadAllBytes(SourcePath), Is.EqualTo(original));
        Assert.That(Directory.Exists(TypesDirectory), Is.False);
    }

    [Test]
    public void Execute_LeavesExistingSiblingUntouched()
    {
        var sibling = SourcePath + ".editbear-backup";
        File.WriteAllText(sibling, "unrelated");

        var result = Execute(["ClassAccessibility"]);

        Assert.That(result.Succeeded, Is.True, () => result.Error);
        Assert.That(File.ReadAllText(sibling), Is.EqualTo("unrelated"));
        Assert.That(Directory.GetFiles(_directory), Is.EquivalentTo(new[] { SourcePath, sibling }));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Execute_WhenReplacementIsBlocked_LeavesOnlyOriginalFiles(bool existingOutput)
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Ignore("Windows file sharing controls replacement.");
        }

        if (existingOutput)
        {
            Directory.CreateDirectory(TypesDirectory);
            File.WriteAllText(Path.Combine(TypesDirectory, "ClassAccessibility.cs"), AccessibilitySource.ReplaceLineEndings("\n") + "\n");
        }

        var original = File.ReadAllBytes(SourcePath);
        var files = Directory.GetFiles(_directory, "*", SearchOption.AllDirectories);
        using var reader = File.OpenRead(SourcePath);

        var result = Execute(["ClassAccessibility", "ClassModifier"]);

        Assert.That(result.Succeeded, Is.False);
        Assert.That(result.Error, Does.Contain(SourcePath));
        Assert.That(File.ReadAllBytes(SourcePath), Is.EqualTo(original));
        Assert.That(Directory.GetFiles(_directory, "*", SearchOption.AllDirectories), Is.EquivalentTo(files));
    }

    private FileEditResult Execute(List<string> names)
    {
        var request = new FileExtractionRequest
        {
            SourcePath = SourcePath,
            Names = names,
            DeclarationKind = "enum",
            DestinationSubdirectory = "Types",
        };

        var source = new SourceEditPlanner();
        var planExtraction = new PlanFileExtractionUseCase(source);
        var extractor = new CSharpEnumExtractor();
        var applyEdits = ApplyFileEditsUseCase.Create();
        var orchestrator = new ExtractEnumsOrchestrator(planExtraction, extractor, applyEdits);
        return orchestrator.Orchestrate([request], preview: false);
    }
}
