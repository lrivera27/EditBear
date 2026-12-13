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
    public void Execute_WithPendingSourceBackup_PreservesRecoveryCopy()
    {
        var original = File.ReadAllBytes(SourcePath);
        var backup = ExtractionFileWriter.SourceBackupPath(SourcePath);
        File.Move(SourcePath, backup);

        var result = Execute(new List<string> { "ClassAccessibility" });

        Assert.That(result.Succeeded, Is.False);
        Assert.That(result.Error, Does.Contain(backup));
        Assert.That(File.ReadAllBytes(backup), Is.EqualTo(original));
        Assert.That(Directory.Exists(TypesDirectory), Is.False);
    }

    [Test]
    public void ReplaceSource_WhenStagedBytesDifferFromPlan_PreservesBackupAndReportsFailure()
    {
        var original = File.ReadAllBytes(SourcePath);
        var staged = Path.Combine(_directory, "different.tmp");
        File.WriteAllText(staged, "unexpected content");
        var expected = System.Text.Encoding.UTF8.GetBytes("expected content");

        var result = new ExtractionFileWriter().ReplaceSource(staged, SourcePath, original, expected);

        Assert.That(result.Applied, Is.True);
        Assert.That(result.Error, Does.Contain("Verification failed"));
        Assert.That(File.ReadAllBytes(ExtractionFileWriter.SourceBackupPath(SourcePath)), Is.EqualTo(original));
        Assert.That(File.ReadAllText(SourcePath), Is.EqualTo("unexpected content"));
    }

    [Test]
    public void ReplaceSource_WithNewerSource_RestoresTheVersionItCaptured()
    {
        var originalBytes = File.ReadAllBytes(SourcePath);
        var newerSource = File.ReadAllText(SourcePath) + "\n// A newer save\n";
        var stagedSource = Path.Combine(_directory, "staged.tmp");
        File.WriteAllText(SourcePath, newerSource);
        File.WriteAllText(stagedSource, "namespace EditBear.Sample;\n");

        var writer = new ExtractionFileWriter();
        var replacement = writer.ReplaceSource(stagedSource, SourcePath, originalBytes);

        Assert.That(replacement.Applied, Is.False);
        Assert.That(replacement.Error, Does.Contain("changed during extraction"));
        Assert.That(File.ReadAllText(SourcePath), Is.EqualTo(newerSource));
        Assert.That(File.Exists(ExtractionFileWriter.SourceBackupPath(SourcePath)), Is.False);
    }

    [TestCase("User edit", false, false)]
    [TestCase("Generated text", true, false)]
    [TestCase("User edit", false, true)]
    public void RollBackOutput_WithAnEditedFile_PreservesTheCurrentBytes(string currentText, bool emitBom, bool longName)
    {
        var name = longName ? new string('A', 243) : "Output";
        var destination = Path.Combine(_directory, name + ".cs");
        File.WriteAllText(destination, currentText, new UTF8Encoding(emitBom));
        var savedBytes = File.ReadAllBytes(destination);

        var writer = new ExtractionFileWriter();
        var result = writer.RollBackOutput(destination, "Generated text", new UTF8Encoding(false));

        Assert.That(result, Does.Contain("preserved"));
        Assert.That(File.ReadAllBytes(destination), Is.EqualTo(savedBytes));
    }

    [Test]
    public void RollBackOutput_WithALongUnchangedFile_RemovesIt()
    {
        var destination = Path.Combine(_directory, new string('A', 243) + ".cs");
        const string generated = "Generated text";
        var encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        File.WriteAllText(destination, generated, encoding);

        var writer = new ExtractionFileWriter();
        var result = writer.RollBackOutput(destination, generated, encoding);

        Assert.That(result, Is.Empty);
        Assert.That(File.Exists(destination), Is.False);
    }

    private FileEditResult Execute(List<string> names)
    {
        var request = new ExtractEnumsRequest
        {
            SourcePath = SourcePath,
            EnumNames = names,
        };

        var useCase = new ExtractEnumsUseCase();
        return useCase.Execute(request);
    }
}
