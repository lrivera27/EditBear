namespace EditBear.Help;

public class EditHelp
{
    public HelpTopic? Resolve(string option)
    {
        var name = option.StartsWith("--", StringComparison.Ordinal) ? option[2..] : option;
        var separator = name.IndexOf('=');

        if (separator < 0)
            return Find(name);

        var operation = name[..separator];

        if (operation is not ("replace" or "replace-total" or "replace-comment" or "in"))
            return null;

        var counts = name[(separator + 1)..].Split(',');
        var valid = counts.All(count => count.Length > 0 && count.All(char.IsAsciiDigit));

        return valid ? Find(operation) : null;
    }

    private HelpTopic? Find(string option) => option switch
    {
        "apply" or "preview" or "next" => new HelpTopic
        {
            Examples = "edit A.cs --replace 1 2 --next B.cs --replace 3 4 --preview  # Use --summary and --apply to write.",
            Details = """
            List files before edits. Absolute paths and ../ paths can span checkouts.
            Repeat the path after --next even for the same file.
            Pass each value as one argument. In PowerShell arrays, wrap concatenated
            values in parentheses, e.g. @('--replace', $old, ($new + $newline)).
            Groups see earlier edits. Each file is written once. Preview * and ?
            patterns first. Apply expands them again.
            End with --preview (paths and method pattern counts), --diff (changed
            lines) or --apply (verified bytes).
            With no mode, a complete edit previews read-only and exits 1.
            Preflight failures leave every group unapplied. Writes can run in parallel.
            An I/O failure can leave other files written. Check the per-file results
            before retrying. No backups. Avoid concurrent saves. Build and test separately.
            """
        },
        "diff" => new HelpTopic
        {
            Examples = """
            edit Cart.cs --in Total --replace 25 30 --diff
            rename Paint.Color.Red Crimson --root src --diff
            """,
            Details = """
            End edit or a C# refactoring with --diff for a read-only line preview.
            It shows each file's original and final lines after all checks. Hunk ranges
            use one-based line numbers. A minus removes a line and a plus adds one.
            Trailing spaces and tabs appear as ␠ and ⇥. Mixed endings use ␍ and ␊.
            Use --preview for paths and counts only. Keep --compact for --preview.
            Replace the final mode with --apply to write.
            """
        },
        "each" => new HelpTopic
        {
            Examples = "edit --each Pricing/Policy.cs Api Jobs Web --in Read --replace 25 30 --apply",
            Details = """
            Put a shared relative .cs or .vb path after --each, followed by explicit
            directories. This selects Api/Pricing/Policy.cs, Jobs/Pricing/Policy.cs
            and Web/Pricing/Policy.cs in that order. No directory search or wildcards.
            Each file must exist. Do not use .. in the shared path. Counts follow
            directory order. Use --each at the start of any group after --next too.
            """
        },
        "compact" => new HelpTopic
        {
            Examples = "edit --compact 'Shop/Client*.cs' --in Read --replace 25 30 --preview",
            Details = """
            For a large preview, put --compact immediately before the first file or
            --each. Read Client{1..12} as Client1 through Client12 inclusive. A range
            stops at a gap. Client{1..3}Tests means Client1Tests through Client3Tests.
            Padded names stay explicit. Check the paths and count. Independent --next
            groups can share a listing per group. Repeated paths or method patterns
            across groups, per-file counts, uneven method counts and --replace-total
            keep individual paths. Remove --compact before --apply. Patterns expand again.
            """
        },
        "details" => new HelpTopic
        {
            Examples = "edit --check-format --details A.cs --replace 1 2 --next B.cs --replace 3 4 --preview",
            Details = """
            Put --details immediately before the first file. See one line per file in
            first-request order, with change counts and contributing group numbers.
            Change numbers in errors count operations on that file across groups.
            Apply verifies the final bytes of each file. A failed write or unverified
            replacement is reported separately, even without --details. Preview the
            whole batch first. To apply independent changes separately, use separate
            commands. Groups may share a file or depend on a combined compiler check.
            """
        },
        "check" => new HelpTopic
        {
            Examples = "edit --check A.cs --in Read --replace OLD NEW --preview",
            Details = """
            C# code edits check each target's nearest .csproj folder within its
            checkout. Projects are checked separately before any writes. Use --check
            to include loose C# files and comment-only edits. Local renames and
            statement extractions always check C#. For loose files outside the
            working tree, checks use their containing folder. VB is not compiled.
            Restored projects resolve packages and C# library dependencies automatically.
            See edit --help project-references. To select assemblies yourself, put
            --reference Library.dll before edit for each trusted dependency.

            For projects containing #if, ordinary text edits check every combination
            of up to four symbols. In a conditional file, use file-wide --replace.
            Count matches across the whole file, including inactive code. Keep all
            directives unchanged. An unreachable branch in an edited file, a new
            compiler error or an invalid alternative stops the batch. Operations
            requiring semantic selection may still require review. Build the project
            to verify the actual target.
            """
        },
        "check-format" => new HelpTopic
        {
            Examples = "edit --check-format Sample.cs --in Count --replace OLD NEW --preview",
            Details = """
            edit --project-references --check-format Specs.cs --replace OLD NEW --apply

            Put --check-format after --check or --project-references if used. Preview
            and apply check the final edits before any write. Keep /// or ''' markers
            on blank lines inside XML docs. In C# blocks avoid new blank lines next
            to braces and extra indentation beyond aligned, unchanged statements.
            Indentation checks skip uncertain cases. This option does not reformat,
            enable compiler checks or run a build. Verified refers to written bytes.
            """
        },
        "project-references" => new HelpTopic
        {
            Examples = "edit --project-references Tests/RuleTests.cs --replace 20 21 --preview",
            Details = """
            edit Core/Rule.cs --replace 'Read()' 'Read(int n)' --next Tests/RuleTests.cs --replace 'Read()' 'Read(2)' --preview

            Use ordinary edit for a batch across trusted, restored projects. Each
            edited caller project sees the planned library sources in either order.
            EditBear checks for new errors before writing. No intermediate build is needed.

            Restore uses obj/project.assets.json and project.nuget.cache, the default
            cache or matching NUGET_PACKAGES, literal package versions and simple
            namespace imports. Direct and transitive C# library references must share
            one net10.0 or net8.0 target. The net8.0 check requires one installed
            matching targeting pack. Keep project references unconditional and unaliased.
            Custom MSBuild logic, generated sources and linked items need separate
            verification. Build and test afterward.

            For one error-free project use --project-references. It requires a valid
            obj/EditBear.references.json when present, or a verified restore otherwise.
            For a build snapshot see edit --help snapshot. For explicit references
            use --reference Library.dll before edit for each trusted assembly. This
            replaces automatic resolution and cannot accompany --project-references.
            """
        },
        "snapshot" => new HelpTopic
        {
            Examples = "edit --project-references Specs.cs --replace OLD NEW --preview",
            Details = """
            To capture a snapshot, run this in the trusted project directory.
            It requires a successful build with the .NET 10 SDK.
            dotnet msbuild Specs.csproj -t:Build -getItem:ReferencePath -getProperty:MSBuildProjectFullPath,TargetPath -getResultOutputFile:obj/EditBear.references.json

            Use --apply to write. Refresh the local snapshot after builds or dependency
            changes. Only use trusted snapshots and outputs. Keep the JSON private.
            For net8.0 use this build command instead. It copies the .NET 8 targeting
            pack into the output's refs folder. Keep that folder with the build.
            dotnet msbuild Specs.csproj -t:Build -p:PreserveCompilationContext=true -getItem:ReferencePath -getProperty:MSBuildProjectFullPath,TargetPath,TargetFramework -getResultOutputFile:obj/EditBear.references.json

            Snapshots require one .csproj, default assembly name, bin/Debug or bin/Release
            with a net10.0 or net8.0 folder, and unique copy-local DLLs matching the
            listed assembly identities. Package references need lib assets. No aliases,
            links or extra --reference flags. For Microsoft.AspNetCore.App declare
            one unconditional FrameworkReference and a literal TargetFramework.
            Use the running SDK installation for managed EditBear, or the machine
            installation under Program Files for native Windows. The snapshot must
            point to its matching Microsoft.AspNetCore.App.Ref pack under packs.
            NuGet-cache paths for that pack are unsupported.
            For Microsoft.NETCore.App, net8.0 requires the copied references and
            net10.0 uses the runtime. The edited source must compile in that scope.
            This does not evaluate MSBuild, run generators or detect all stale inputs.
            Build and test separately.
            """
        },
        "replace" => new HelpTopic
        {
            Examples = "edit 'Row?.cs' --in 'Load(int)' --replace=2 '25' '80' --preview",
            Details = """
            --replace Old New expects one exact match per file. Use =N for N matches
            or --replace=1,2 in expanded path order. With --in, match whole numbers
            (25 skips 125 and 25.5) and quote strings, e.g. --replace '"old"' '"new"'.
            With a method pattern, require the count in every selected method.
            See edit --help in for --in=8 'Get*' and --details.
            For uneven counts across methods or files see edit --help replace-total.
            Use --replace-comment for comments. At a line's first token use relative
            indentation for new blocks. File-wide edits are literal.
            Old must contain non-whitespace text. To remove a blank line, keep
            the nearby code in both arguments, e.g. --replace "Run();`n`n" "Run();`n"
            in PowerShell.
            """
        },
        "replace-total" => new HelpTopic
        {
            Examples = """
            edit 'Item?.cs' --replace-total Old New --preview
            edit 'Item?.cs' --replace-total=12 Old New --apply
            """,
            Details = """
            Use a file-wide literal when match counts differ across a group of files.
            Preview reports the total for each option, in order. Apply requires a
            positive count after = and checks it again. Each --next starts a group.
            Each --replace-total must match somewhere in its group. A file can lack
            one of the literals if the batch changes that file another way.
            Use --details to see per-file counts. A total cannot detect matches
            moving between files. To enforce a distribution use --replace=1,2.

            edit Client.cs --in 'Fetch*' --replace-total 25 100 --preview
            edit Client.cs --in=8 'Fetch*' --replace-total=12 25 100 --apply
            After --in count code matches across the selected method bodies.
            A method can have zero, one or several matches. For patterns confirm
            the selected method count per file with --in=N and the total across
            the group with --replace-total=N. Every file still needs a change.
            Totals cannot detect matches moving between methods.
            """
        },
        "replace-comment" or "comments" => new HelpTopic
        {
            Examples = "edit ../App/Store.cs --in 'Read(int)' --replace-comment 'old wording' 'new wording' --preview",
            Details = """
            edit Client.cs --in=8 'Get*' --replace-comment v1 v2 --apply
            Only match text inside a single C# or VB comment, including XML docs.
            Omit --in for the whole file. With --in include the method's attached
            comments and documentation. Use =N or =1,2 for exact counts per file.
            For a pattern, preview first and count matches per selected method.
            Keep delimiters intact and escape XML special characters. Matching uses
            active branches. Each batch verifies the text outside comments.
            """
        },
        "before" or "after" => new HelpTopic
        {
            Examples = "edit Store.cs --in Save --before 'Write();' 'Open();' --after 'Write();' 'Close();' --diff",
            Details = """
            --before Anchor Text and --after Anchor Text copy the first or last
            nonblank line's indent. Supply one unique, case-sensitive literal anchor.
            One trailing line break ends the inserted text. Each additional break
            leaves a blank line. To keep // and /// intact in Windows Git Bash, use
            MSYS2_ARG_CONV_EXCL='//' dotnet "$cli" --summary edit A.cs --before '/// <param' '/// <summary>Read.</summary>' --apply
            With --in, prefer a short code anchor. A line can include its complete
            trailing comment. To append with --replace, repeat the original anchor
            unchanged before the newline. Use --replace-comment to change comments.
            """
        },
        "between" => new HelpTopic
        {
            Examples = "edit A.cs --in Load --between '/*start*/' '/*end*/' ' Read(); ' --apply",
            Details = """
            --between Left Right Text keeps both unique literal anchors and replaces
            everything inside. Preserve line breaks after line comments. Include
            indentation. Use --replace to check old text.
            """
        },
        "in" => new HelpTopic
        {
            Examples = "edit Cart.cs --in 'Total(int)' --replace 25 30 --diff  # Body only.",
            Details = """
            --in Method scopes code edits to the body until another --in or --next.
            edit --details Client.cs --in 'Client.Get*(int)' --replace 25 50 --preview
            edit Client.cs --in=8 'Client.Get*(int)' --replace 25 50 --apply
            edit A.cs B.cs --in=2,3 'Read*' --rename size limit --apply
            Quote * (zero or more characters) and ? (one character) in the method
            name. The optional owner and declared parameter types are exact. VB
            ignores case. A pattern selects all matching methods, including overloads.
            Preview first. Add --details before the files for names and line numbers.
            On apply use --in=N for N methods per file, or --in=2,3 for two in the
            first file and three in the second. Counts follow expanded path order.
            Required for --replace-total, --replace-comment, --before, --after,
            --between and C# local --rename patterns. Apply rechecks the selection.
            --replace=N requires N code matches in each method. --replace-total=N
            requires N across the group and allows methods with no matches.
            For one exact method keep using --in without a count. Repeat --in for
            different overloads or owners.
            edit Store.cs --in 'Read(int)' --replace 25 30 --in 'Read(string)' --replace 4 6 --apply
            """
        },
        "body" => new HelpTopic
        {
            Examples = "edit Cart.cs --body Total 'return quantity * price;' --body Count 'items.Count' --apply",
            Details = """
            Use --body Get 'return count;' without braces, or only the expression for =>.
            Repeat --body for exact targets. Use declared parameter types for overloads.
            edit Store.cs --body 'Read(int)' 'rows + 1' --body 'Read(string)' 'text.Length' --apply
            C# body edits preserve #region, #nullable and #pragma warning. Use --in
            with --replace to edit code inside regions. Files with #if are refused.
            VB body edits check syntax. Keep statements on separate lines and avoid
            VB directives. For multiline literal data use --in with --replace.
            """
        },
        "rename" => new HelpTopic
        {
            Examples = "--summary edit A.cs B.cs --in Get --rename size limit --rename ok valid --apply",
            Details = """
            edit A.cs --in 'Get*(int)' --rename size limit --preview
            --summary edit A.cs --in=8 'Get*(int)' --rename size limit --apply
            C# follows captures. Select one unambiguous local per method per step.
            VB needs an exact method and simple arithmetic.
            """
        },
        "extract" or "extract-lines" => new HelpTopic
        {
            Examples = """
            edit Cart.cs --in Total --extract ComputeTotal --preview
            edit Cart.cs --in Total --extract-lines 8-14 ComputeTotal --diff
            """,
            Details = """
            For simple calculations use --in Total --extract ComputeTotal.
            For C# select whole sibling statements
            with --in Total --extract-lines 8-14 ComputeTotal (one-based file lines).
            Use a synchronous method with at most one output. Review control flow.
            """
        },
        "add-method" => new HelpTopic
        {
            Examples = "edit A.cs --add-method 'public int Year() => _clock.Year;' --apply",
            Details = """
            Supply one complete method. Add it before inserting calls to its name
            in the same edit. Spacing follows nearby methods.
            """
        },
        "property" or "properties" => new HelpTopic
        {
            Examples = "edit Row.cs --properties 'int Rank' 'string Name' --preview",
            Details = """
            Use --property or --properties in one class. Initializers are optional.
            C# accepts a single expression. VB accepts quoted strings, integers, True,
            False, Nothing, String.Empty or New Object(). Check nullable settings.
            """
        },
        "add-dependency" or "inject" => new HelpTopic
        {
            Examples = "edit Store.cs --add-dependency IClock --preview  # Updates one class. Use add-dependency for callers.",
            Details = """
            --add-dependency updates one class only. Update callers separately.
            For C# use --add-dependency IClock --position 1 to insert first and check
            the project. Use the standalone command to update callers in the same plan.
            """
        },
        _ => null
    };
}
