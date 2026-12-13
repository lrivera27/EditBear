using System.Security.Cryptography;
using System.Text;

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
            var lockError = LockTargets(plans, gates);
            if (lockError.Length > 0)
            {
                return Failure(lockError);
            }

            return ValidateAndApply(plans);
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

    private static string LockTargets(IReadOnlyList<PlannedSourceEdit> plans, List<Mutex> gates)
    {
        var files = plans.SelectMany(plan => plan.Destinations.Prepend(plan.SourcePath));
        var identity = new FilePathIdentity(rejectUnmappedDevicePaths: false);
        foreach (var path in files.Select(identity.GetFilePath).Distinct(StringComparer.Ordinal))
        {
            var mutexName = GetMutexName(path);
            var gate = new Mutex(false, mutexName);
            if (!TryEnter(gate))
            {
                gate.Dispose();
                return $"Another edit is writing to '{path}'. Retry from the latest version.";
            }

            gates.Add(gate);
        }

        return string.Empty;
    }

    private static FileEditResult ValidateAndApply(IReadOnlyList<PlannedSourceEdit> plans)
    {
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
        var createdFiles = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var result = new FileEditResult();
        var applied = false;

        try
        {
            Directory.CreateDirectory(destinationDirectory);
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
                FileWriter.Write(destination, expected);
                createdFiles.Add(destination, expected);
                if (!FileContent.Matches(destination, expected))
                {
                    result.Error = $"Verification failed. '{destination}' differs from the plan.";
                    return result;
                }
            }

            var updated = FileContent.Encode(plan.Content.RemainingSource, encoding);
            applied = FileWriter.TryReplace(sourcePath, plan.OriginalBytes, updated);
            if (!applied)
            {
                result.Error = SourceChangedError(sourcePath);
                return result;
            }

            result.FilePaths = plan.Destinations;
            result.ChangedFilePaths.Add(sourcePath);
            result.ChangedFilePaths.AddRange(createdFiles.Keys);
            if (!FileContent.Matches(sourcePath, updated))
            {
                result.Error = $"Verification failed. '{sourcePath}' differs from the plan.";
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            result.Error = $"Could not edit '{sourcePath}'. {exception.Message}";
        }
        finally
        {
            if (!applied)
            {
                foreach (var file in createdFiles)
                {
                    result.Error += RemoveGeneratedFile(file.Key, file.Value);
                }
            }
        }

        return result;
    }

    private static string RemoveGeneratedFile(string path, byte[] expected)
    {
        // Check the exact file removed from the project before discarding it
        var temporary = FileWriter.TemporaryPath(path);
        try
        {
            File.Move(path, temporary);
            if (FileContent.Matches(temporary, expected))
            {
                File.Delete(temporary);
                return string.Empty;
            }

            File.Move(temporary, path);
            return $" Preserved changes to '{path}'.";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return $" Check '{path}' and '{temporary}'. {exception.Message}";
        }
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

        var keyBytes = Encoding.UTF8.GetBytes(key);
        var hash = SHA256.HashData(keyBytes);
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
