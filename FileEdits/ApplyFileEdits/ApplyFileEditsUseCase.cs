using EditBear.CreateClasses;

namespace EditBear.FileEdits;

internal class ApplyFileEditsUseCase(SourceEditWriter applySource, ClassFileWriter writeClasses)
{
    public FileEditResult Execute<TPlan>(
        IEnumerable<TPlan> plans,
        bool preview,
        bool rejectUnmappedDevicePaths = true) where TPlan : FileEditPlan
    {
        var validated = new List<TPlan>();
        var error = ValidatePlans(plans, rejectUnmappedDevicePaths, validated);
        if (error.Length > 0)
        {
            return new FileEditResult { Error = error };
        }

        if (preview)
        {
            var paths = validated.SelectMany(plan => plan.PreviewPaths).ToList();
            return new FileEditResult { ChangedFilePaths = paths };
        }

        // Independent source edits share locks. Ordered workflows supply FileEditPlan steps
        if (validated is IReadOnlyList<PlannedSourceEdit> sources)
        {
            return applySource.Write(sources);
        }

        return ApplyInOrder(validated);
    }

    public static ApplyFileEditsUseCase Create()
    {
        var applySource = new SourceEditWriter();
        var writeClasses = new ClassFileWriter();
        return new ApplyFileEditsUseCase(applySource, writeClasses);
    }

    private static string ValidatePlans<TPlan>(
        IEnumerable<TPlan> plans,
        bool rejectUnmappedDevicePaths,
        List<TPlan> validated) where TPlan : FileEditPlan
    {
        var pathIdentity = new FilePathIdentity(rejectUnmappedDevicePaths);
        var affectedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var plan in plans)
        {
            if (plan.Error.Length > 0)
            {
                return plan.Error;
            }

            var overlap = ReservePaths(plan, pathIdentity, affectedPaths);
            if (overlap.Length > 0)
            {
                return overlap;
            }

            validated.Add(plan);
        }

        return FindParentConflict(affectedPaths);
    }

    private FileEditResult ApplyInOrder(IReadOnlyList<FileEditPlan> plans)
    {
        // Check both sides of a move before inserting, then recheck each under its write lock
        if (plans.Count > 1)
        {
            foreach (var source in plans.OfType<PlannedSourceEdit>())
            {
                var error = SourceEditWriter.Validate(source);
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
                return applySource.Write(extraction);
            case PlannedClassFiles creation:
                return writeClasses.Write(creation);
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
