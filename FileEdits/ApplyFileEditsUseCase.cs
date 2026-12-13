using EditBear.Batch;
using EditBear.CreateClasses;

namespace EditBear.FileEdits;

internal class ApplyFileEditsUseCase
{
    public FileEditResult Execute<TRequest>(
        IReadOnlyList<TRequest> requests,
        bool preview,
        Func<TRequest, PlannedSourceEdit> plan)
    {
        if (requests.Count == 1)
        {
            return Execute([plan(requests[0])], preview);
        }

        var plans = new PlannedSourceEdit[requests.Count];
        Parallel.For(0, requests.Count, index =>
        {
            plans[index] = plan(requests[index]);
        });

        return Execute(plans, preview);
    }

    public FileEditResult Execute(IReadOnlyList<PlannedSourceEdit> plans, bool preview)
    {
        return ValidateAndApply(plans, preview, rejectUnmappedDevicePaths: true, new ApplySourceEditUseCase().Execute);
    }

    public FileEditResult Execute(IEnumerable<FileEditPlan> plans, bool preview, bool rejectUnmappedDevicePaths = true)
    {
        return ValidateAndApply(plans, preview, rejectUnmappedDevicePaths, ApplyInOrder);
    }

    private static FileEditResult ValidateAndApply<TPlan>(
        IEnumerable<TPlan> plans,
        bool preview,
        bool rejectUnmappedDevicePaths,
        Func<IReadOnlyList<TPlan>, FileEditResult> apply) where TPlan : FileEditPlan
    {
        var pathIdentity = new BatchPathIdentity(rejectUnmappedDevicePaths);
        var affectedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var validated = new List<TPlan>();
        foreach (var plan in plans)
        {
            if (plan.Error.Length > 0)
            {
                return new FileEditResult { Error = plan.Error };
            }

            var overlap = ReservePaths(plan, pathIdentity, affectedPaths);
            if (overlap.Length > 0)
            {
                return new FileEditResult { Error = overlap };
            }

            validated.Add(plan);
        }

        var conflict = FindParentConflict(affectedPaths);
        if (conflict.Length > 0)
        {
            return new FileEditResult { Error = conflict };
        }

        if (preview)
        {
            return new FileEditResult { ChangedFilePaths = validated.SelectMany(plan => plan.PreviewPaths).ToList() };
        }

        return apply(validated);
    }

    private static FileEditResult ApplyInOrder(IReadOnlyList<FileEditPlan> plans)
    {
        var result = new FileEditResult();
        foreach (var plan in plans)
        {
            var applied = Apply(plan);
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

    private static FileEditResult Apply(FileEditPlan plan)
    {
        return plan switch
        {
            PlannedSourceEdit extraction => new ApplySourceEditUseCase().Execute(extraction),
            PlannedClassFiles creation => new WriteClassFilesUseCase().Execute(creation),
            _ => throw new InvalidOperationException($"Unsupported batch plan '{plan.GetType().Name}'."),
        };
    }

    private static string ReservePaths(FileEditPlan plan, BatchPathIdentity identity, HashSet<string> affectedPaths)
    {
        try
        {
            if (plan.SourcePath.Length > 0 && !affectedPaths.Add(identity.GetFilePath(plan.SourcePath)))
            {
                return $"'{plan.SourcePath}' is affected by multiple steps. Use one step per source file.";
            }

            foreach (var path in plan.Destinations)
            {
                if (!affectedPaths.Add(identity.GetFilePath(path)))
                {
                    return $"'{path}' is affected by multiple steps.";
                }
            }

            return string.Empty;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return $"Could not compare batch paths. {exception.Message}";
        }
    }

    private static string FindParentConflict(HashSet<string> affectedPaths)
    {
        foreach (var path in affectedPaths)
        {
            for (var parent = Path.GetDirectoryName(path); parent is not null; parent = Path.GetDirectoryName(parent))
            {
                if (affectedPaths.Contains(parent))
                {
                    return $"'{parent}' is affected by multiple steps. It is both a file and a parent directory for '{path}'.";
                }
            }
        }

        return string.Empty;
    }
}
