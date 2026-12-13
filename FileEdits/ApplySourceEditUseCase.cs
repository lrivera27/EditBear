using System.Security.Cryptography;
using System.Text;
using EditBear.Batch;
using EditBear.ExtractEnums;

namespace EditBear.FileEdits;

internal class ApplySourceEditUseCase
{
    public FileEditResult Execute(PlannedSourceEdit plan)
    {
        return Execute([plan]);
    }

    public FileEditResult Execute(IReadOnlyList<PlannedSourceEdit> plans)
    {
        // Hold each file mutex on this thread until all independent writes finish
        var gates = new List<Mutex>();
        try
        {
            var files = plans.SelectMany(plan => plan.Destinations.Prepend(plan.SourcePath));
            var identity = new BatchPathIdentity(rejectUnmappedDevicePaths: false);
            foreach (var path in files.Select(identity.GetFilePath).Distinct(StringComparer.Ordinal))
            {
                var gate = new Mutex(false, GetMutexName(path));
                if (!TryEnter(gate))
                {
                    gate.Dispose();
                    return Failure($"Another edit is writing to '{path}'. Retry from the latest version.");
                }

                gates.Add(gate);
            }

            if (plans.Count == 1)
            {
                var error = Validate(plans[0]);
                return error.Length > 0 ? Failure(error) : ApplyPlan(plans[0]);
            }

            // A stale target must stop the whole group before any other file is changed
            var conflicts = new string[plans.Count];
            Parallel.For(0, plans.Count, index => conflicts[index] = Validate(plans[index]));
            var conflict = conflicts.FirstOrDefault(error => error.Length > 0);
            if (conflict is not null)
            {
                return Failure(conflict);
            }

            var results = new FileEditResult[plans.Count];
            Parallel.For(0, plans.Count, index => results[index] = ApplyPlan(plans[index]));

            // Report every completed edit in request order, including after an I/O failure
            var errors = results.Where(result => !result.Succeeded).Select(result => result.Error);
            return new FileEditResult
            {
                FilePaths = results.SelectMany(result => result.FilePaths).ToList(),
                ChangedFilePaths = results.SelectMany(result => result.ChangedFilePaths).ToList(),
                Error = string.Join(Environment.NewLine, errors),
            };
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return Failure($"Could not lock the affected files. {exception.Message}");
        }
        finally
        {
            foreach (var gate in gates)
            {
                gate.ReleaseMutex();
                gate.Dispose();
            }
        }
    }

    private static string Validate(PlannedSourceEdit plan)
    {
        try
        {
            var sourceError = PlanSourceEditUseCase.ValidateSource(plan.SourcePath);
            if (sourceError.Length > 0)
            {
                return sourceError;
            }

            var currentBytes = File.ReadAllBytes(plan.SourcePath);
            if (!currentBytes.AsSpan().SequenceEqual(plan.OriginalBytes))
            {
                return SourceChangedError(plan.SourcePath);
            }

            return PlanFileExtractionUseCase.ValidateDestinations(plan.SourcePath, plan.DestinationDirectory, plan.Content);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return $"Could not validate '{plan.SourcePath}'. {exception.Message}";
        }
    }

    private static FileEditResult ApplyPlan(PlannedSourceEdit plan)
    {
        var sourcePath = plan.SourcePath;
        var destinationDirectory = plan.DestinationDirectory;
        var encoding = plan.Encoding;
        var stagedSource = NewFileWriter.TemporaryPath(sourcePath);
        var createdFiles = new Dictionary<string, string>(StringComparer.Ordinal);
        var writer = new ExtractionFileWriter();
        var result = new FileEditResult();
        var applied = false;

        try
        {
            Directory.CreateDirectory(destinationDirectory);
            var expectedSource = FileContent.Encode(plan.Content.RemainingSource, encoding);
            File.WriteAllBytes(stagedSource, expectedSource);
            foreach (var entry in plan.Content.Sources)
            {
                var destination = Path.Combine(destinationDirectory, entry.Key + ".cs");
                var destinationExists = File.Exists(destination);
                // A previous interrupted run may already have written this exact file
                if (destinationExists && !PlanFileExtractionUseCase.IsExistingOutput(destination, entry.Value))
                {
                    result.Error = $"'{destination}' changed during extraction.";
                    return result;
                }

                if (destinationExists)
                {
                    continue;
                }

                var expected = FileContent.Encode(entry.Value, encoding);
                NewFileWriter.Write(destination, expected);
                createdFiles.Add(destination, entry.Value);
                if (!FileContent.Matches(destination, expected))
                {
                    result.Error = $"Verification failed. '{destination}' differs from the plan.";
                    return result;
                }
            }

            var currentBytes = File.ReadAllBytes(sourcePath);
            if (!currentBytes.AsSpan().SequenceEqual(plan.OriginalBytes))
            {
                result.Error = SourceChangedError(sourcePath);
                return result;
            }

            var replacement = writer.ReplaceSource(stagedSource, sourcePath, plan.OriginalBytes, expectedSource);
            applied = replacement.Applied;
            result.Error = replacement.Error;
            if (applied)
            {
                result.FilePaths = plan.Destinations;
                result.ChangedFilePaths.Add(sourcePath);
                result.ChangedFilePaths.AddRange(createdFiles.Keys);
            }

            return result;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            result.Error = $"Could not edit '{plan.SourcePath}'. {exception.Message}";
            return result;
        }
        finally
        {
            if (!applied)
            {
                result.Error += RollBackCreatedFiles(writer, createdFiles, encoding);

                try
                {
                    File.Delete(stagedSource);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    result.Error += $" Could not remove temporary file '{stagedSource}'. {exception.Message}";
                }
            }
        }
    }

    private static string RollBackCreatedFiles(ExtractionFileWriter writer, Dictionary<string, string> createdFiles, Encoding encoding)
    {
        var errors = new StringBuilder();
        foreach (var file in createdFiles)
        {
            var error = writer.RollBackOutput(file.Key, file.Value, encoding);
            if (error.Length == 0)
            {
                continue;
            }

            errors.Append(' ').Append(error);
        }

        return errors.ToString();
    }

    private static string SourceChangedError(string sourcePath)
    {
        return $"'{sourcePath}' changed during the edit. Try again from its latest version.";
    }

    private static string GetMutexName(string path)
    {
        var key = path;
        if (OperatingSystem.IsWindows())
        {
            key = path.ToUpperInvariant();
        }

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(key));
        return "EditBear.FileExtraction." + Convert.ToHexString(hash);
    }

    private static bool TryEnter(Mutex gate)
    {
        try
        {
            return gate.WaitOne(0);
        }
        catch (AbandonedMutexException)
        {
            return true;
        }
    }

    private static FileEditResult Failure(string error)
    {
        return new FileEditResult
        {
            Error = error,
        };
    }
}
