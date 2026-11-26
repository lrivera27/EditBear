using System.Security.Cryptography;
using System.Text;

namespace EditBear.ExtractEnums;

public class ExtractEnumsUseCase
{
    public ExtractEnumsResult Execute(ExtractEnumsRequest request)
    {
        var batch = new ExtractEnumBatchRequest
        {
            Steps = [request],
        };

        return Execute(batch);
    }

    public ExtractEnumsResult Execute(ExtractEnumBatchRequest request)
    {
        if (request.Steps.Count == 0)
        {
            return Failure("Supply at least one extraction step.");
        }

        var planner = new EnumExtractionPlanner();
        var plans = new List<PlannedEnumExtraction>();
        var affectedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var step in request.Steps)
        {
            var plan = planner.Plan(step);
            if (plan.Error.Length > 0)
            {
                return Failure(plan.Error);
            }

            if (!affectedPaths.Add(plan.SourcePath))
            {
                return Failure($"'{plan.SourcePath}' is affected by multiple steps. Combine enum names from the same source into one step.");
            }

            foreach (var destination in plan.Destinations)
            {
                if (!affectedPaths.Add(destination))
                {
                    return Failure($"'{destination}' is affected by multiple steps.");
                }
            }

            plans.Add(plan);
        }

        var result = new ExtractEnumsResult();
        foreach (var plan in plans)
        {
            if (request.Preview)
            {
                result.ChangedFilePaths.Add(plan.SourcePath);
                result.ChangedFilePaths.AddRange(plan.NewDestinations);
                continue;
            }

            var applied = ApplyExtraction(plan);
            result.FilePaths.AddRange(applied.FilePaths);
            result.ChangedFilePaths.AddRange(applied.ChangedFilePaths);
            if (!applied.Succeeded)
            {
                result.Error = applied.Error;
                return result;
            }
        }

        return result;
    }

    private static ExtractEnumsResult ApplyExtraction(PlannedEnumExtraction plan)
    {
        try
        {
            using var gate = new Mutex(false, GetMutexName(plan.TypesDirectory));
            if (!TryEnter(gate))
            {
                return Failure("Another extraction is writing to this Types folder. Try again when it finishes.");
            }

            try
            {
                var sourceError = EnumExtractionPlanner.ValidateSource(plan.SourcePath);
                if (sourceError.Length > 0)
                {
                    return Failure(sourceError);
                }

                var currentBytes = File.ReadAllBytes(plan.SourcePath);
                if (!currentBytes.AsSpan().SequenceEqual(plan.OriginalBytes))
                {
                    return Failure(SourceChangedError(plan.SourcePath));
                }

                var destinationError = EnumExtractionPlanner.ValidateDestinations(plan.SourcePath, plan.TypesDirectory, plan.Extraction);
                if (destinationError.Length > 0)
                {
                    return Failure(destinationError);
                }

                return ApplyPlan(plan);
            }
            finally
            {
                gate.ReleaseMutex();
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return Failure($"Could not extract enums from '{plan.SourcePath}'. {exception.Message}");
        }
    }

    private static ExtractEnumsResult ApplyPlan(PlannedEnumExtraction plan)
    {
        var sourcePath = plan.SourcePath;
        var typesDirectory = plan.TypesDirectory;
        var encoding = plan.Encoding;
        Directory.CreateDirectory(typesDirectory);

        var stagedSource = TemporaryPath(sourcePath);
        var createdFiles = new Dictionary<string, string>(StringComparer.Ordinal);
        var writer = new ExtractionFileWriter();
        var result = new ExtractEnumsResult();
        var applied = false;

        try
        {
            File.WriteAllText(stagedSource, plan.Extraction.RemainingSource, encoding);
            foreach (var entry in plan.Extraction.EnumSources)
            {
                var destination = Path.Combine(typesDirectory, entry.Key + ".cs");
                if (File.Exists(destination))
                {
                    // A previous interrupted run may already have written this exact file
                    if (!EnumExtractionPlanner.IsExistingOutput(destination, entry.Value))
                    {
                        result.Error = $"'{destination}' changed during extraction.";
                        return result;
                    }

                    continue;
                }

                WriteNewFile(destination, entry.Value, encoding);
                createdFiles.Add(destination, entry.Value);
            }

            var currentBytes = File.ReadAllBytes(sourcePath);
            if (!currentBytes.AsSpan().SequenceEqual(plan.OriginalBytes))
            {
                result.Error = SourceChangedError(sourcePath);
                return result;
            }

            var replacement = writer.ReplaceSource(stagedSource, sourcePath, plan.OriginalBytes);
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
            result.Error = $"Could not extract enums. {exception.Message}";
            return result;
        }
        finally
        {
            if (!applied)
            {
                foreach (var file in createdFiles)
                {
                    var rollbackError = writer.RollBackOutput(file.Key, file.Value, encoding);
                    if (rollbackError.Length > 0)
                    {
                        result.Error += " " + rollbackError;
                    }
                }
            }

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

    private static string SourceChangedError(string sourcePath)
    {
        return $"'{sourcePath}' changed during extraction. Try again from its latest version.";
    }

    private static void WriteNewFile(string path, string contents, Encoding encoding)
    {
        var temporaryPath = TemporaryPath(path);
        try
        {
            File.WriteAllText(temporaryPath, contents, encoding);
            File.Move(temporaryPath, path);
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }

    private static string TemporaryPath(string path)
    {
        return path + ".editbear-" + Guid.NewGuid().ToString("N") + ".tmp";
    }

    private static string GetMutexName(string directory)
    {
        var key = directory;
        if (OperatingSystem.IsWindows())
        {
            key = directory.ToUpperInvariant();
        }

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(key));
        return "EditBear.ExtractEnums." + Convert.ToHexString(hash);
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

    private static ExtractEnumsResult Failure(string error)
    {
        return new ExtractEnumsResult
        {
            Error = error,
        };
    }
}
