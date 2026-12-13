using EditBear.ChangeSignature;
using EditBear.CreateClasses;
using EditBear.EditSource;
using EditBear.ExtractEnums;
using EditBear.ExtractTypes;
using EditBear.FileEdits;
using EditBear.ImplementInterface;

namespace EditBear.Batch;

internal class BatchOrchestrator
{
    public FileEditResult Orchestrate(ChangeSignatureRequest request, out SignaturePlan plan)
    {
        plan = new PlanSignatureChangeUseCase().Execute(request);
        if (plan.Error.Length > 0)
        {
            return new FileEditResult { Error = plan.Error };
        }

        return Orchestrate(plan.Files, request.Preview);
    }

    public FileEditResult Orchestrate(IReadOnlyList<PlannedSourceEdit> plans, bool preview)
    {
        return ValidateAndApply(plans, preview, rejectUnmappedDevicePaths: true, new ApplySourceEditUseCase().Execute);
    }

    public ImplementationResult Orchestrate(ImplementInterfaceRequest request)
    {
        var result = new ImplementationResult();
        var plan = new PlanImplementationsUseCase().Execute(request);
        if (plan.Error.Length > 0)
        {
            result.Files.Error = plan.Error;
            return result;
        }

        if (request.Apply || request.Preview)
        {
            var files = plan.Sources.Select(output => PlanClassFilesUseCase.PlanFiles(
                Path.GetDirectoryName(output.Key)!,
                new Dictionary<string, string> { [Path.GetFileName(output.Key)] = output.Value }));
            result.Files = ValidateAndApply(files, request.Preview, rejectUnmappedDevicePaths: true, ApplyInOrder);
        }

        if (request.Preview || !result.Files.Succeeded)
        {
            return result;
        }

        result.Files.Error = new VerifyImplementationsUseCase().Execute(request, plan);
        if (result.Files.Succeeded)
        {
            result.VerifiedFiles = plan.Sources.Count;
            result.Properties = plan.PropertiesPerClass * result.VerifiedFiles;
            result.Assignments = plan.HasConstructor ? result.Properties : 0;
        }

        return result;
    }

    public FileEditResult Orchestrate(IReadOnlyList<ExtractTypesRequest> requests, bool preview)
    {
        return RunSourceEdits(requests, preview, new PlanTypeExtractionUseCase().Execute);
    }

    public FileEditResult Orchestrate(IReadOnlyList<EditSourceRequest> requests, bool preview)
    {
        return RunSourceEdits(requests, preview, new PlanSourceChangesUseCase().Execute);
    }

    private FileEditResult RunSourceEdits<TRequest>(
        IReadOnlyList<TRequest> requests,
        bool preview,
        Func<TRequest, PlannedSourceEdit> plan) where TRequest : class, IFileEditRequest
    {
        if (requests.Count <= 1)
        {
            return Orchestrate((IReadOnlyList<IFileEditRequest>)requests, preview);
        }

        var plans = new PlannedSourceEdit[requests.Count];
        Parallel.For(0, requests.Count, index =>
        {
            plans[index] = plan(requests[index]);
        });

        return Orchestrate(plans, preview);
    }

    public FileEditResult Orchestrate(IReadOnlyList<IFileEditRequest> steps, bool preview)
    {
        var requireOrdinaryPaths = steps.Any(step => step is CreateClassFilesRequest or ExtractTypesRequest or EditSourceRequest);
        return ValidateAndApply(steps.Select(Plan), preview, requireOrdinaryPaths, ApplyInOrder);
    }

    private static FileEditPlan Plan(IFileEditRequest step)
    {
        return step switch
        {
            EditSourceRequest edit => new PlanSourceChangesUseCase().Execute(edit),
            ExtractEnumsRequest extraction => new PlanEnumExtractionUseCase().Execute(extraction),
            ExtractTypesRequest extraction => new PlanTypeExtractionUseCase().Execute(extraction),
            CreateClassFilesRequest creation => new PlanClassFilesUseCase().Execute(creation),
            _ => throw new InvalidOperationException($"Unsupported batch request '{step.GetType().Name}'."),
        };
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

            foreach (var path in plan.Destinations.Concat(plan.ReservedPaths))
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
