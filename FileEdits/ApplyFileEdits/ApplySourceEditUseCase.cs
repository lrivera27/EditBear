using EditBear.ManageFiles;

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
        using var locks = new SourceEditLocks();
        try
        {
            var lockError = locks.Acquire(plans);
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
            FailedSourceWrites = results.SelectMany(result => result.FailedSourceWrites).ToList(),
            Error = string.Join(Environment.NewLine, errors),
        };
    }

    internal static string Validate(PlannedSourceEdit plan)
    {
        try
        {
            var sourceError = plan.RemoveSource
                ? PlanFileRemovalUseCase.Validate(plan)
                : PlanSourceEditUseCase.ValidateSource(plan.SourcePath);
            if (sourceError.Length > 0)
            {
                return sourceError;
            }

            var currentBytes = File.ReadAllBytes(plan.SourcePath);
            if (!currentBytes.AsSpan().SequenceEqual(plan.OriginalBytes))
            {
                return SourceChangedError(plan.SourcePath);
            }

            if (plan.RemoveSource)
            {
                return string.Empty;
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
        if (plan.RemoveSource)
        {
            return ApplyRemoval(plan);
        }

        var sourcePath = plan.SourcePath;
        var createdFiles = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var result = new FileEditResult();
        var applied = false;

        try
        {
            result.Error = WriteDestinations(plan, createdFiles);
            if (result.Error.Length > 0)
            {
                return result;
            }

            if (plan.CreateDestinationsOnly)
            {
                if (!FileContent.Matches(sourcePath, plan.OriginalBytes))
                {
                    result.Error = SourceChangedError(sourcePath);
                    return result;
                }

                applied = true;
                result.FilePaths = plan.Destinations;
                result.ChangedFilePaths.AddRange(createdFiles.Keys);
                return result;
            }

            var updated = FileContent.Encode(plan.Content.RemainingSource, plan.Encoding);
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
                    result.Error += RemoveIfUnchanged(file.Key, file.Value);
                }
            }

            // Replacement can succeed even when the subsequent byte check fails
            if (!result.Succeeded)
            {
                result.FailedSourceWrites.Add(sourcePath);
            }
        }

        return result;
    }

    private static string WriteDestinations(PlannedSourceEdit plan, Dictionary<string, byte[]> createdFiles)
    {
        if (plan.Content.Sources.Count == 0)
        {
            return string.Empty;
        }

        var destinationDirectory = plan.DestinationDirectory;
        Directory.CreateDirectory(destinationDirectory);
        foreach (var entry in plan.Content.Sources)
        {
            var destination = Path.Combine(destinationDirectory, entry.Key + ".cs");
            var destinationExists = File.Exists(destination);
            // A previous interrupted run may already have written this exact file
            if (destinationExists && !PlanFileExtractionUseCase.IsExistingOutput(destination, entry.Value))
            {
                return $"'{destination}' changed during extraction.";
            }

            if (destinationExists)
            {
                continue;
            }

            var expected = FileContent.Encode(entry.Value, plan.Encoding);
            FileWriter.Write(destination, expected);
            createdFiles.Add(destination, expected);
            if (!FileContent.Matches(destination, expected))
            {
                return $"Verification failed. '{destination}' differs from the plan.";
            }
        }

        return string.Empty;
    }

    private static FileEditResult ApplyRemoval(PlannedSourceEdit plan)
    {
        var result = new FileEditResult();
        try
        {
            // Keep the original until its new copy verifies
            if (plan.Destinations is [var target])
            {
                Directory.CreateDirectory(plan.DestinationDirectory);
                var destinationBytes = plan.DestinationBytes ?? plan.OriginalBytes;
                FileWriter.Write(target, destinationBytes);
                result.ChangedFilePaths.Add(target);
                if (!FileContent.Matches(target, destinationBytes))
                {
                    result.Error = $"Verification failed. '{target}' differs from the plan.";
                    return result;
                }
            }

            result.Error = RemoveIfUnchanged(plan.SourcePath, plan.OriginalBytes);
            if (result.Error.Length == 0)
            {
                result.ChangedFilePaths.Add(plan.SourcePath);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            result.Error = $"Could not move '{plan.SourcePath}'. {exception.Message}";
        }

        return result;
    }

    private static string RemoveIfUnchanged(string path, byte[] expected)
    {
        // Check the exact file removed from the project before discarding it
        var temporary = FileWriter.TemporaryPath(path);
        try
        {
            File.Move(path, temporary);
            try
            {
                if (!FileContent.Matches(temporary, expected) || Path.Exists(path))
                {
                    return $" Preserved changes to '{path}'.";
                }

                File.Delete(temporary);
            }
            finally
            {
                if (Path.Exists(temporary))
                {
                    File.Move(temporary, path);
                }
            }

            return Path.Exists(path) ? $" Verification failed. '{path}' still exists." : string.Empty;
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

    private static FileEditResult Failure(string error)
    {
        return new FileEditResult
        {
            Error = error,
        };
    }
}
