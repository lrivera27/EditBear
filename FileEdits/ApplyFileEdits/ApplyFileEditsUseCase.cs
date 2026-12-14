using EditBear.CreateClasses;

namespace EditBear.FileEdits;

internal class ApplyFileEditsUseCase(ApplySourceEditUseCase applySource, WriteClassFilesUseCase writeClasses)
{
    public FileEditResult Execute<TRequest>(
        IReadOnlyList<TRequest> requests,
        bool preview,
        Func<TRequest, PlannedSourceEdit> plan)
    {
        if (requests.Count == 1)
        {
            var single = plan(requests[0]);
            return Execute([single], preview);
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
        return ValidateAndApply(plans, preview, rejectUnmappedDevicePaths: true, applySource.Execute);
    }

    public FileEditResult Execute(IEnumerable<FileEditPlan> plans, bool preview, bool rejectUnmappedDevicePaths = true)
    {
        return ValidateAndApply(plans, preview, rejectUnmappedDevicePaths, ApplyInOrder);
    }

    public static ApplyFileEditsUseCase Create()
    {
        var applySource = new ApplySourceEditUseCase();
        var writeClasses = new WriteClassFilesUseCase();
        return new ApplyFileEditsUseCase(applySource, writeClasses);
    }

    private static FileEditResult ValidateAndApply<TPlan>(
        IEnumerable<TPlan> plans,
        bool preview,
        bool rejectUnmappedDevicePaths,
        Func<IReadOnlyList<TPlan>, FileEditResult> apply) where TPlan : FileEditPlan
    {
        var pathIdentity = new FilePathIdentity(rejectUnmappedDevicePaths);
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

    private FileEditResult ApplyInOrder(IReadOnlyList<FileEditPlan> plans)
    {
        // Check both sides of a move before inserting, then recheck each under its write lock
        if (plans.Count > 1)
        {
            foreach (var source in plans.OfType<PlannedSourceEdit>())
            {
                var error = ApplySourceEditUseCase.Validate(source);
                if (error.Length > 0)
                {
                    return new FileEditResult { Error = error };
                }
            }
        }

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

    private FileEditResult Apply(FileEditPlan plan)
    {
        switch (plan)
        {
            case PlannedSourceEdit extraction:
                return applySource.Execute(extraction);
            case PlannedClassFiles creation:
                return writeClasses.Execute(creation);
            default:
                var planType = plan.GetType().Name;
                throw new InvalidOperationException($"Unsupported file plan '{planType}'.");
        }
    }

    private static string ReservePaths(FileEditPlan plan, FilePathIdentity identity, HashSet<string> affectedPaths)
    {
        try
        {
            if (plan.SourcePath.Length > 0)
            {
                var source = identity.GetFilePath(plan.SourcePath);
                if (!affectedPaths.Add(source))
                {
                    return $"'{plan.SourcePath}' is affected by multiple steps. Use one step per source file.";
                }
            }

            foreach (var path in plan.Destinations)
            {
                var destination = identity.GetFilePath(path);
                if (!affectedPaths.Add(destination))
                {
                    return $"'{path}' is affected by multiple steps.";
                }
            }

            return string.Empty;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return $"Could not compare file paths. {exception.Message}";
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
