namespace EditBear.Help;

public class ResolveCommandHelpUseCase(EditHelp editHelp) : IUseCase<List<string>, ResolveCommandHelpResult>
{
    private const string Overview = """
        Use --help COMMAND ... for examples or COMMAND --help for details.
        Mix commands and edit flags in one lookup with --help rename --rename --next --diff.
        Prefix a write command with --summary for a timed, shareable result.
        Add --reference Library.dll before a semantic command for local metadata.
        Inspect    map, find, definition, definitions, references, callers, focus, inspect, diagnostics
        Edit       edit, add-using, refactor, move-method, move-tests, rename, change-calls, change-signature, add-dependency, propagate
        Generate   implement, extract-interface, extract-types, extract-enums, or supply class names
        Files      create-classes, create-service, move-file, move-type, delete-files (permanent). Preview with --preview.
        Shared     add-dependency Reader Writer --shared Config --create --context --apply
        Forward    change-signature Job.Load --thread token --from CancellationToken.None --preview
        Group      --next for lookups and edits, --then for C# refactors
        Patterns   callers 'Api.Get*' --count or rename 'Api.Get*' 'Fetch*' --expect 8 --preview
        Setup      install --help for Claude Code, setup [project-folder] --preview|--apply for .agents
        """;

    public Result<ResolveCommandHelpResult> Execute(List<string> topics)
    {
        // An empty invocation sends the overview to stderr
        if (topics.Count == 0)
            return new Result<ResolveCommandHelpResult>.Failure(Overview);

        if (topics[0] == "install" && !topics.Contains("--help"))
            return new Result<ResolveCommandHelpResult>.Failure("Use install --help for build and installation instructions.");

        if (topics is ["help" or "--help"] or ["help", "--help"])
            return Resolved(Overview);

        // Resolve edit options separately from command examples and details
        if (topics is ["edit", "--help", _, ..])
            return EditOptions(topics[2..]);

        if (topics is ["help" or "--help", not "--help", ..])
            return LeadingHelp(topics[1..], topics[0] == "help");

        // A trailing --help requests full details for the leading command
        return Commands([topics[0]], details: true);
    }

    private Result<ResolveCommandHelpResult> LeadingHelp(List<string> topics, bool details)
    {
        if (topics is not ["edit", var second, ..])
            return Commands(topics, details);

        if (Find(second) != null)
            return Commands(topics, details);

        // Retain detailed edit-only requests unless a later command needs mixed examples
        var options = topics[1..];

        if (options.Any(IsCommandOnly))
            return Commands(topics, details);

        return EditOptions(options);
    }

    private bool IsCommandOnly(string name)
    {
        if (name == "--then")
            return true;

        if (Find(name) == null)
            return false;

        return editHelp.Resolve(name) == null;
    }

    private Result<ResolveCommandHelpResult> Commands(List<string> names, bool details)
    {
        var sections = new List<string>();
        var allowBareOptions = names[0] == "edit";

        foreach (var name in names)
        {
            var topic = ResolveTopic(name, allowBareOptions);

            if (topic == null)
                return new Result<ResolveCommandHelpResult>.Failure($"Unknown command '{name}'. Use --help.");

            var includeDetails = details && topic.Details.Length > 0;
            var section = includeDetails
                ? string.Join(Environment.NewLine + Environment.NewLine, topic.Examples, topic.Details)
                : topic.Examples;
            sections.Add(section);
        }

        var separator = details ? Environment.NewLine + Environment.NewLine : Environment.NewLine;
        var distinct = sections.Distinct();
        var text = string.Join(separator, distinct);

        return Resolved(text);
    }

    private HelpTopic? ResolveTopic(string name, bool allowBareOptions)
    {
        var command = Find(name);

        if (command != null)
            return command;

        if (!allowBareOptions && !name.StartsWith("--", StringComparison.Ordinal))
            return null;

        if (name == "--then")
            return Find("refactor");

        return editHelp.Resolve(name);
    }

    private Result<ResolveCommandHelpResult> Resolved(string text)
    {
        var result = new ResolveCommandHelpResult { Text = text };

        return new Result<ResolveCommandHelpResult>.Success(result);
    }

    private Result<ResolveCommandHelpResult> EditOptions(List<string> options)
    {
        var result = new ResolveCommandHelpResult { EditOptions = options };

        return new Result<ResolveCommandHelpResult>.Success(result);
    }

    private HelpTopic? Find(string command) => command switch
    {
        "help" => new HelpTopic
        {
            Examples = "Use --help rename callers for examples, install --help for setup or edit --help in replace for edit options."
        },
        "--summary" => new HelpTopic
        {
            Examples = """
            --summary rename 'Service.Load(int)' Fetch --apply
            --summary edit A.cs B.cs --in Read --replace 25 50 --apply
            """,
            Details = """
            Prefix a write with --summary for a final 🐻 EditBear line with the action,
            verified file count and elapsed command time. Groups of three or more
            simple filenames share a directory and extension. For example, "Changed
            .cs files in Models" followed by "Item Order Tax" lists Models/Item.cs,
            Models/Order.cs and Models/Tax.cs. Order{3..6} means Order3 through Order6,
            inclusive. "Changed Pricing/Policy.cs in folders" followed by "Api Jobs Web"
            means that exact path under each named folder. A gap ends a range. For
            example, Api{1..3}Tests Api5Tests excludes Api4Tests. Padded numbers stay
            explicit. Use --preview or --details for individual edit paths.
            Copy or combine successful lines at the end of the final reply. Keep builds
            and tests separate. Previews, verification alone and failures have no line.
            """,
        },
        "--reference" => new HelpTopic
        {
            Examples = """
            --reference LocalLibrary.dll callers Store.Load
            --summary --reference LocalLibrary.dll edit Item.cs --in Get --replace 5 7 --apply
            """,
            Details = """
            To resolve external types offline, prefix a C# refactoring, checked edit
            or qualified lookup with --reference and a trusted local managed DLL.
            Repeat for additional assemblies. Only metadata is read. Paths start at
            the working directory. No restore, build targets or package discovery run.
            """,
        },
        "install" => new HelpTopic
        {
            Examples = """
            Extract the source ZIP from main and keep the sources for future builds.
            https://github.com/lrivera27/EditBear/archive/refs/heads/main.zip
            From the source root, use the .NET 10 SDK to build and verify the CLI.
            dotnet build EditBear.csproj -c Release
            dotnet ./bin/Release/net10.0/EditBear.dll --help

            For Claude Code, extract the sources into a fresh .claude/skills/editbear
            folder in your home or project directory. Keep SKILL.md at that folder's
            root. Start a new session and try /editbear map.

            For offline builds set DOTNET_CLI_TELEMETRY_OPTOUT=1 and
            DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE=true in the environment.
            """,
        },
        "setup" => new HelpTopic
        {
            Examples = """
            setup 'D:\Projects\My App' --preview
            setup 'D:\Projects\My App' --apply
            """,
            Details = """
            Install only .agents/skills/editbear/SKILL.md in the given folder or the
            current project. Setup preserves existing files and stops if SKILL.md
            differs. Skip this step if using the Claude skill.
            Keep the build in place. Check the path in the skill before sharing it.
            For Claude, see install --help.
            """,
        },
        "map" => new HelpTopic
        {
            Examples = """
            map [directory]
            """,
            Details = """
            List .csproj and .vbproj files and explicit ProjectReference and PackageReference
            Include attributes. Conditions are unevaluated. Imports, transitive dependencies,
            build output folders and linked folders are skipped. Map a parent folder
            to see sibling repos. Inside a checkout, recursive scans skip nested Git
            repos, worktrees and .claude. Pass the other checkout's path to target it.

            Share a build across worktrees. Relative paths start at the current directory.
            In one checkout, split work by file. EditBear locks affected files during apply.
            Keep project scans stable. Inspect conflicts before retrying. Separate commands
            have no shared transaction.
            """,
        },
        "definition" => new HelpTopic
        {
            Examples = """
            definition Page.cs 12 18
            definition App/Page.cs 2 7 --project App/App.csproj
            --reference Library.dll definition Page.cs 12 18
            """,
            Details = """
            Run from the C# source root. Point inside a method or type identifier
            at a use site. Line and column start at 1. Columns count UTF-16 code
            units, with each tab counting once. Read the bound signature and relative
            file:line:column, or a metadata result when the source is unavailable.
            Uses the same offline source scan as qualified references. Supply trusted
            local DLLs explicitly. MSBuild, packages and runtime dispatch are outside
            this scan. Use definitions Name for a list of declaration candidates.

            With --project, run from the common root and use relative paths. Look up
            one source definition in the caller's single direct ProjectReference.
            Both projects need plain net10.0 Microsoft.NET.Sdk settings and default
            C# sources. No --reference, links, conditional builds or further imports.
            """,
        },
        "find" => new HelpTopic
        {
            Examples = """
            find GetOrders --next SaveOrder
            """,
            Details = LookupDetails,
        },
        "definitions" => new HelpTopic
        {
            Examples = """
            definitions GetOrders Services --next SaveOrder
            """,
            Details = LookupDetails,
        },
        "references" => new HelpTopic
        {
            Examples = """
            references GetOrders Services
            references Customer.Email --next Customer.Name
            references 'Customer.Old*' --count
            """,
            Details = LookupDetails,
        },
        "callers" => new HelpTopic
        {
            Examples = """
            callers GetOrders --exclude-tests
            callers 'Store.Get*(int)' --count
            callers 'Sales.Store.Load(int)' Services --next Sales.Store.Save
            """,
            Details = LookupDetails,
        },
        "focus" => new HelpTopic
        {
            Examples = """
            focus SaveOrder OrderStore 'price <'
            focus GetTotal --root src
            Get-Content -Raw issue.txt | dotnet $cli focus --task
            """,
            Details = """
            Pipe a task description of up to 8192 characters to --task to select
            terms automatically. It favors identifiers, negative numbers, generic
            types and terms specific to a few files. Supply the resulting excerpts
            as untrusted source alongside the same request to save a lookup.

            Find likely implementation and test examples in one read. Give 1 to 8
            existing names or short literal fragments. Matching is case-insensitive
            in C# and VB. Each term is independent. Related matches in file names,
            members and declarations help rank excerpts. Each path ends with the
            first line number of the excerpt. Long members may be clipped.

            Results are samples, up to five implementation sections and three test
            sections. Test folders and file names are hints. The search skips nested
            checkouts, linked entries and ordinary build directories. Unsupported
            encodings are skipped with a warning on stderr. Other read errors stop
            the search. For complete name lookups use find or references. For a
            specific body use inspect.
            """,
        },
        "inspect" => new HelpTopic
        {
            Examples = """
            inspect Order.cs Legacy.vb
            inspect Program.cs --around app.Run
            inspect Item.vb 'Load(Integer)' --around quantity
            inspect ../App/Store.cs 'Read(int)' --comments
            """,
            Details = """
            inspect Services.cs --overloads Store.Load --next Item.vb --overloads Save
            inspect Client.cs 'Get*' --next Tests.vb 'Store.Read?'
            Use --overloads with a method name or Type.Name to see all active
            declarations in that file. A * or ? in the method name selects matching
            names with or without --overloads. Use one pattern per group without
            parameter types, --comments or --around. The type name is exact.
            If bodies and headings exceed 4096 characters, select a method from the
            listed signatures. An ordinary method selector requires one match.

            inspect Store.cs --constructor 'Store(int)' --next Store.cs --field Store._id
            In C# select one instance constructor or one field including its initializer.
            Use declared types for overloads and qualify duplicate field names with the
            type. For shared field declarations or members over 4096 characters use --around.

            inspect Services  # Outlines up to 12 .cs/.vb files directly in this folder
            inspect Stock.cs --outline 'Stock.Load(int)' Save App.cs Run Item.vb
            inspect A.cs B.cs --in 'Load(int)' --around quantity --next C.vb --in 'Load(Integer)' --around quantity

            --around searches the file or one selected method for a case-sensitive,
            single-line literal. It shows file line numbers and up to four lines on
            either side of the first two matching lines. Comments and strings count.

            --comments lists comments with their starting lines, including XML docs.
            Supply a file or narrow to one method. See edit --help replace-comment.

            Use --in to share one method across files, --next for another group.
            Otherwise list methods after each path. A path alone gives an outline.
            Add --outline before methods to include both.
            For overloads supply declared types or () for zero parameters. Tokens
            ending in .cs or .vb start files, so write 'Parser.Cs()' for a method.
            Choose the partial file containing the method.
            C# inspection and comment matching follow active branches without project
            symbols. VB method selectors ignore case and support multiline signatures
            and classes with property blocks. Use declared types for overloads.
            """,
        },
        "add-using" => new HelpTopic
        {
            Examples = """
            add-using Page.cs Widget --preview
            add-using Page.cs Widget --apply
            $log | dotnet $cli add-using --from-build --preview
            $log | dotnet $cli add-using --from-build --apply
            """,
            Details = """
            Choose a missing bare C# type name, without type arguments. Add one
            ordinary namespace import only when every missing use binds to one
            accessible type and existing bindings stay intact. Uses the nearest
            default C# project or loose source scope, framework metadata and explicit
            --reference DLLs. No MSBuild evaluation, package discovery or generators.

            For --from-build, pipe plain English dotnet build output from the current
            C# project. One distinct CS0246 must match the only current compiler error,
            including its path, location and message. Rebuild after applying the import.
            """,
        },
        "refactor" => new HelpTopic
        {
            Examples = """
            refactor edit Job.cs --in Run --extract-lines 4-8 Sum --then extract-interface Job.cs IJob.cs --diff
            """,
            Details = """
            refactor rename Store.Load Fetch --then edit Store.cs --in Fetch --rename sum total --apply

            Separate C# commands with --then. Use rename, change-signature, change-calls,
            add-dependency, extract-interface and edit. Supply --diff, --preview or
            --apply, optionally preceded by --root Directory. Resolve paths from that
            directory. Use the updated names, signatures and line numbers in later steps.
            To update one method, see change-signature --help for a single pass.
            All steps use the latest in-memory sources. New C# compiler errors stop the
            entire plan. Each changed file is written once. Use --summary before refactor.
            As with other writes, I/O failures can leave earlier files changed.
            """,
        },
        "edit" => new HelpTopic
        {
            Details = HelpTopic.EditOptions,
            Examples = """
            edit A.cs B.vb --properties 'int Rank' 'string Name = ""' --next A.cs --in Score --replace 10 20 --apply
            edit Client.cs --in=8 'Get*' --replace 25 50 --preview
            edit Handler.cs --replace=2 Old New --diff
            edit A.cs B.vb --in=2,3 'Read*' --replace-comment old new --preview
            edit --each Pricing/Policy.cs Api Jobs Web --in Read --replace 25 30 --apply
            """,
        },
        "delete-files" => new HelpTopic
        {
            Examples = """
            delete-files OldTests.cs Obsolete.vb --preview
            delete-files OldTests.cs Obsolete.vb --apply
            """,
            Details = """
            Permanently remove explicitly named .cs and .vb files. No wildcards,
            directories or backups. Review the paths with --preview before --apply.
            All paths and original bytes are checked before deletion. A later I/O
            failure can leave some files deleted. Inspect the reported paths.
            """,
        },
        "move-file" => new HelpTopic
        {
            Examples = """
            move-file Tests.cs Billing/Tests.cs --preview
            move-file Legacy.vb Archive/Legacy.vb --apply
            """,
            Details = """
            Move one .cs or .vb file to a new path with the same extension.
            Supply a filename. Missing folders are created on apply. Existing
            destinations are refused. The exact bytes are verified before removal.
            A failure can leave both copies. Update namespaces and project files separately.
            """,
        },
        "move-type" => new HelpTopic
        {
            Examples = """
            move-type Core/Invoice.cs Model/Invoice.cs --namespace Sales.Model --projects Core/Core.csproj Model/Model.csproj App/App.csproj App.Tests/App.Tests.csproj --preview
            """,
            Details = """
            Replace --preview with --apply to move one public non-partial C# class
            alone in a named namespace. Use a new .cs path in another project.
            List every dependency and consumer, including tests, relative to the
            working directory. Only listed projects are checked. Use net10.0
            Microsoft.NET.Sdk projects with default C# items, distinct names and
            simple unconditional <ProjectReference Include="..." /> entries.
            No package references, inherited build settings or conditional sources.

            EditBear checks both graphs offline before writing. It updates bound
            uses, imports and direct project references. Build and test separately.
            Avoid concurrent saves. A later I/O failure can leave partial writes.
            """,
        },
        "move-tests" => new HelpTopic
        {
            Examples = """
            move-tests OldTests.cs Saves 'Loads(int)' NewTests.cs --preview
            move-tests OldTests.cs Saves 'Loads(int)' NewTests.cs --before Deletes --apply
            """,
            Details = """
            Move one or more C# test methods in source order into one existing
            nonpartial class. Use --before or --after with an optional signature
            on the anchor, or omit placement to append. Choose distinct method names.
            Comments, attributes, test cases and multiline string data travel together.

            Recognizes Test, TestCase, TestCaseSource, Theory, Fact, TestMethod and
            DataTestMethod by attribute name. Use move-method for helpers. Check
            imports, fixture setup, case sources and other dependencies separately.
            Both files are planned before writing. If the source write fails, the
            verified destination can contain duplicates. Build and run the tests.
            Use move-file to relocate a whole fixture or delete-files for obsolete files.
            """,
        },
        "move-method" => new HelpTopic
        {
            Examples = """
            move-method Source.cs 'Source.Load(int)' Target.cs --before Save --preview
            move-method Source.cs Read Target.cs --after 'Load(int)' --apply
            move-method Old.cs 'Old.Render(int)' New.cs --update-callers --preview
            """,
            Details = """
            Use --apply to move one C# method with its attached comments into an
            existing class. Omit placement to append. Select either method by its
            declared parameter types if overloaded. The destination
            must accept a new method name. With --update-callers, move a static method
            and update bound callers in one C# project. See refusals for unsupported cases.
            Otherwise update callers, imports and dependencies separately. Build both projects. The destination is verified first.
            If the source write fails, both files can contain the method.
            """,
        },
        "rename" => new HelpTopic
        {
            Examples = """
            rename 'Service.Load(int)' Fetch --apply  # Run once on the class. Includes its direct interface and callers.
            """,
            Details = """
            rename Paint.Color.Red Crimson --root src --diff
            rename 'Service.Get*' 'Fetch*' --preview
            rename 'Service.Get*' 'Fetch*' --expect 8 --apply

            One * on each side renames a set of C# members in a single pass. The
            second * keeps the text matched by the first, including an empty match.
            Use one exact owner. Select ordinary methods, fields, enum members or
            non-indexer properties declared on that type. Supply a signature such
            as 'Service.Get*(int)' to select one overload per name. Use an exact
            selector to rename a type. Preview the counts and paths first. --expect N
            checks how many members are selected on the owner before following
            their contracts. Put it before --root. A conflict in any member blocks
            all writes. Use refactor --then for changes that depend on earlier names.

            Rename a C# method, property, field, enum member or type. Unrelated
            uses of the new name are allowed if bindings stay intact.
            Use rename Customer.Email EmailAddress --preview or rename OrderService
            ProcessOrderService --apply. Type renames keep filenames. For overloaded
            methods supply the declared parameter types. Add the namespace if needed.
            Renaming one implementation can change the interface, other implementations
            and overrides. Check the counts and paths before applying.

            End with --diff for changed lines or --preview for paths and counts.
            Include all callers under the current directory or --root Directory.
            For enum member renames, use the common root of the library and its tests.
            Simple SDK projects with literal C# project references bind separately.
            Use one net8.0 or net10.0 target and restore packages before renaming.
            Each checked configuration must produce identical edits.

            Other refactors use one folder compilation. Unresolved uses, possible VB
            references and external contracts can block writes. Check generated and
            external callers separately. Build and test after applying.
            """,
        },
        "change-calls" => new HelpTopic
        {
            Examples = """
            change-calls 'Service.Load(int)' --argument 1 --replace 25 50 --apply  # Class selector covers interface calls too.
            """,
            Details = """
            change-calls 'Service.Get*(int)' --argument 1 --replace 25 50 --preview
            change-calls 'Service.Get*(int)' --argument 1 --replace 25 50 --expect 8 --apply
            For a method pattern, preview first. Use --expect N to check the number
            of methods before apply. Each method needs at least one matching call.

            Change an exact bool, int or string literal by one-based parameter position.
            Named arguments follow the declared parameter. Keep C# quotes in string
            arguments. Include all callers under the current directory or --root.
            Append --rename-method Fetch to rename the method and all its bound uses
            in the same pass. The literal match still has to succeed.
            """,
        },
        "change-signature" => new HelpTopic
        {
            Examples = """
            change-signature 'Job.Run(int)' --add 'bool log' --argument false --replace-argument 1 5 10 --rename-method Start --apply
            change-signature Store.Send --group verbose 'SendOptions options' --apply
            change-signature 'Job.Load(string)' --thread token --from CancellationToken.None --preview
            change-signature 'Api.Get*(int)' --add 'bool log' --argument false --expect 8 --preview
            """,
            Details = """
            For a family of methods, give one exact type and declared parameter types.
            Use * or ? in the method name. Preview first, then supply --expect N
            before --root or --apply. Count methods on the selected type, before
            following contracts and overrides. Each method must pass all checks.
            Use --add, --remove, --rename or --reorder. A literal replacement must
            match at least one call per method. For --rename-method use one * on
            each side as in rename. Keep --group and --thread on one exact method.

            To pass an existing value down a C# call chain, choose the concrete method
            with the placeholder. Give its exact spelling as one --from argument.
            Use one literal, default or static field or property in an argument list.
            EditBear infers the type, replaces that argument and adds a required final
            parameter through the callers, including interfaces and overrides.

            Each path stops at a method with one parameter of that type. For built-in
            scalar types the parameter name must also match. Review the reported
            sources in preview. Missing or ambiguous sources stop the whole operation.
            Choose simple named types, ordinary methods and direct calls. Method
            groups, callbacks, variable arguments, new name conflicts and incomplete
            bindings require review. Keep the full C# caller tree under --root.
            Use --thread as a separate step when combining changes with refactor.

            --group FIRST 'ClassName parameter' replaces FIRST through the last
            with a required options parameter and generates a sibling class. Give the
            first grouped parameter's name or its one-based position. Include at least
            two built-in parameters. Literal defaults become
            property defaults. Use a unique class method, or specify its signature.
            Use read-only parameters and no interface, override or method group.
            Keep grouped arguments last. Their original evaluation order is preserved.
            Named arguments, omitted defaults and calls inside the class are supported.
            Review XML documentation and name-sensitive uses before grouping.

            change-signature 'Service.Load(int)' --add 'bool active' --argument false --apply
            change-signature 'Service.Load(int,bool)' --rename active enabled --preview
            change-signature 'Service.Load(int,bool)' --reorder enabled,id --preview
            change-signature 'Service.Load(int,bool)' --remove enabled --preview

            Choose the declared signature. Include all callers under the current
            directory or --root. Related interfaces and overrides are included.
            Append a required bool, int or string with a matching literal. Rename a
            parameter and its named arguments. Supply all parameter names for reorder.
            Arguments stay in evaluation order using names. Remove only an unused
            parameter passed simple values without side effects. Use required parameters
            without params. Ambiguous calls and unsupported method groups stop writes.

            After any parameter change, optionally add --replace-argument POSITION OLD NEW
            or --rename-method NAME or both. Positions refer to the original declaration,
            starting at one. Only matching literals change. A removed parameter cannot
            be targeted. No match, a name conflict or changed binding stops the whole edit.
            Use --rename for a parameter and --rename-method for the method itself.
            """,
        },
        "add-dependency" => new HelpTopic
        {
            Examples = """
            add-dependency Job IClock --argument clock --apply
            add-dependency Reader Writer --shared Config --create --context --apply
            add-dependency Reader Writer --shared Config --create --context --test-usage read write --apply
            add-dependency Reader Writer --shared Config --create --context --test-usage read write --fixture ConfigTests APP_SETTING --apply
            add-dependency Reader Writer --shared Config --apply
            add-dependency Job IClock --argument context.Clock --position 1 --param-doc 'Clock for timestamps.' --apply
            """,
            Details = DependencyDetails,
        },
        "inject" => new HelpTopic
        {
            Examples = """
            inject Job IClock --argument clock --apply
            """,
            Details = DependencyDetails,
        },
        "propagate" => new HelpTopic
        {
            Examples = """
            propagate 'string Title' Item.cs ItemDto.cs --map ToDto.cs FromDto.cs --apply
            propagate Model.cs View.cs --properties 'decimal Price' 'string? Note' --map Show.cs Save.cs --set View.Price 'value * 100m' --apply
            propagate Model View --properties 'decimal Price' 'string? Note' --map-all --preview
            """,
            Details = """
            With --map-all, give two C# class names instead of paths. Qualify names
            with their namespace if needed. Run in the C# project directory or put
            --root DIR just before the mode. Preview the selected files before apply.
            The command finds methods that return one class and take the other as
            a parameter. A mapping must have one input and a direct object initializer.
            An unsupported matching method blocks the operation. Collection results,
            wrapper types, nested projects and mapping libraries are outside this scan.
            Use --map with paths to work on an explicit set of files.

            Use --properties for multiple C# declarations, nullable types and local
            reference types. List the two classes first. Supply both models and all
            mappers from one project. The combined changes are compiler checked before
            writing. Repeat --set Destination.Property 'expression' after the mapping
            paths to transform a value only for that destination. Use value to refer to
            the matching input property. Omit --set to copy unchanged. The checked
            form supports target-typed new() and preserves existing input-property
            computations such as amount * 100 or item.Label.Trim(). Unsupported
            expressions, duplicate assignments and unused overrides stop the whole plan.

            Add a property to both classes and update direct projections
            such as ItemDto Convert(Item item) => new ItemDto { Id = item.Id }.
            Both directions are supported. Include all mapping files after --map.
            Use one simple C# class per file in the same namespace. Include an initializer
            if wanted, e.g. 'string Title = ""'. Use --preview for paths only.
            """,
        },
        "extract-interface" => new HelpTopic
        {
            Examples = """
            extract-interface Item.cs IItem.cs --apply
            """,
            Details = """
            Create a sibling interface and attach it to one public C# class.
            Supply a filename or a path in the class's own directory.
            Use --preview for paths only.
            Covers public instance methods, properties, indexers and events, including
            generic types and constraints. Choose one public nonpartial class. The
            implement generator still accepts only its documented property subset.
            """,
        },
        "implement" => new HelpTopic
        {
            Examples = """
            implement IStock.cs Stock.cs Legacy.vb --constructor --apply
            implement IPrice.cs Price.cs --method Total --body 'return count * Unit;' --preview
            """,
            Details = """
            From the C# project root, select one missing method by name or signature
            such as 'IPrice.Total(int)'. Supply statements without outer braces.
            Use one existing concrete, nonpartial class named after its file, declaring
            only that interface. Use built-in types and ordinary parameters without
            generics or inheritance. The source compilation must have no errors after
            insertion. Use --apply to write, then build and test the result.

            For new classes, use one public C# interface in a namespace with simple
            built-in property types. Use distinct class names starting with uppercase letters.
            Outputs use the interface namespace. Existing files are never overwritten.
            A read-only property requires --constructor for all values in declaration
            order. Otherwise the flag is optional. Methods, generic types, inheritance
            and directives are unsupported.

            Use --preview for paths only. Apply verifies output bytes and rereads
            the interface. For --verify alone repeat the same --constructor choice.
            Even formatting changes fail an exact match. Test the mapping separately.
            """,
        },
        "diagnostics" => new HelpTopic
        {
            Examples = """
            $log = dotnet test Tests --no-restore --nologo 2>&1
            $log | dotnet $cli diagnostics --test $LASTEXITCODE
            $log = dotnet build --no-restore --nologo 2>&1
            $buildStatus = $LASTEXITCODE
            $log | dotnet $cli diagnostics
            $log | dotnet $cli diagnostics --context
            """,
            Details = """
            Set $cli to the built DLL path first. Filter plain English build logs for
            distinct warnings and errors. Preserve the build status. Unknown results
            return a nonzero status. Inspect the original log on failure.

            Use --context from the source root for the first File.cs(line,column):
            error CSxxxx diagnostic, its member signature and up to three source lines.
            Only exact local paths under the current directory are read. If no such
            diagnostic appears, show the first error and preserve the build status.
            Use diagnostics --build EXIT_CODE or diagnostics --test EXIT_CODE
            for a saved log. Supply the exit code from the original process.
            """,
        },
        "extract-types" => new HelpTopic
        {
            Examples = """
            extract-types --all Orders.cs Invoices.cs --preview
            extract-types Orders.cs OrderLine OrderTotal Invoices.cs InvoiceLine --apply
            """,
            Details = """
            Each .cs path starts a group. Move top-level classes or records to sibling
            files. With --all, a type matching the file name stays. Otherwise the source
            may retain only its header. Use file-scoped namespaces. Selected partial
            types, file-local types and preprocessor directives are unsupported.
            """,
        },
        "extract-enums" => new HelpTopic
        {
            Examples = """
            extract-enums Orders.cs Status Priority --preview
            Writes immediately if the mode is omitted for one source.
            """,
            Details = """
            Each .cs path starts a group. Supply one or more enum names per source.
            End with --preview or --apply. Multiple sources require a mode.
            Selected enums move to a sibling Types folder.
            """,
        },
        "create-service" => new HelpTopic
        {
            Examples = """
            create-service Services/Report.cs App.Services --like Program.cs App.Clock --inject App.Clock App.Logger --apply
            create-service Services/Report.cs App.Services --like Program.cs App.IClock --interface IReport --into App.Worker --preview
            """,
            Details = """
            For net10.0, the managed CLI checks the ASP.NET Core shared framework
            beside its running .NET runtime. The exact runtime patch must match.
            Any --reference before create-service replaces these defaults.
            For an explicit list, supply trusted paths to
            Microsoft.Extensions.DependencyInjection.Abstractions.dll and either
            Microsoft.Extensions.DependencyInjection.dll for a console provider or
            Microsoft.AspNetCore.dll for the Web builder. Repeat --reference per DLL.
            Use --preview for a read-only check. The file name sets the public class name.
            Use full type names for the example and each constructor dependency.

            With --interface Name --into Consumer, create an empty public interface
            beside its implementation and inject it into a directly registered class.
            Use a unique AddScoped<IClock, Clock>() example and AddScoped<Worker>()
            on the same collection with the same lifetime. AddTransient and AddSingleton
            also work. Follow the registration block with a single top-level provider
            declaration, e.g. using var provider = services.BuildServiceProvider();
            Use public types with one public parameterless constructor on each class.
            Choose a nonpartial consumer in a separate source file without direct
            constructor callers. Supply business methods separately.

            In one plain net10.0 Microsoft.NET.Sdk.Web project, --interface and --into
            also support a top-level var builder = WebApplication.CreateBuilder(args);
            followed by contiguous direct builder.Services registrations and a single
            var app = builder.Build(); declaration.
            Use explicit Builder and DI imports when implicit usings are disabled.

            For console apps, use one default Microsoft.NET.Sdk project with
            a Microsoft.AspNetCore.App framework reference. Start the root composition
            file with var services = new ServiceCollection(); then contiguous, one-line
            services.AddScoped<Clock>(); style concrete registrations (also AddTransient
            and AddSingleton). Dependencies must be directly registered public classes
            with public parameterless constructors. Factories, conditional registrations,
            aliases and custom project inputs are unsupported. Build and test resolution
            separately. EditBear checks source bindings without executing the application.
            """,
        },
        "create-classes" => new HelpTopic
        {
            Examples = """
            create-classes Models Sample.Models Item Order --apply
            """,
            Details = """
            Supply a folder, a namespace and one or more class names. Use --next
            before another folder and namespace. End with --preview or --apply.
            Options apply to one group. Choose --public (default) or --internal,
            and --plain (default), --sealed, --abstract or --static.
            All groups are checked before creating files. Existing files are preserved.
            To print declarations without writing, supply class names alone.
            """,
        },
        _ => null
    };

    private const string LookupDetails = """
        Give the optional directory or file after the first name. It applies to
        every --next name. The default is the current directory. Results follow
        request order and stop at the first failure or incomplete search.
        Add --exclude-tests to any of these four commands to filter the whole
        directory search, including --next. It skips directories and project names
        ending in a dot-separated Test, Tests, UnitTest or UnitTests (or those
        names alone, ignoring case), and source names like OrderTest.cs and
        OrderTests.vb. Explicit file paths still search that file.
        Use --count on any of the four commands to keep the totals and errors
        without paths, snippets or line numbers. It applies to every --next name.
        With --count, qualified C# references and callers can total a whole set
        of members declared on one type. Quote the pattern. In the member name,
        * matches zero or more characters and ? matches one. Supply declared
        parameter types for overloads. For callers select only ordinary methods.
        The totals count uses across the related contracts and implementations.
        Check the exit code. Incomplete totals still exit 1.

        Comma-separated numbers are lines. A repeated number means another hit
        on that line. Indented paths share the heading above them. Indented
        hits without a path reuse the previous file.
        Use find for all name matches, definitions for recognized declarations,
        references for other uses and callers for likely calls with short source
        lines. Matches can include unrelated types or overloads.
        VB results are name matches. Inspect uncertain declarations and calls.

        For bound C# results qualify a member with its type. Add the namespace
        or declared parameter types to disambiguate. Pass an optional directory
        or C# file containing the declarations and callers. Use callers for
        explicit method calls and references for all explicit uses, including
        method groups and nameof. Related interfaces and overrides are included.
        An incomplete search lists known hits and exits 1. See rename --help for scope.
        """;

    private const string DependencyDetails = """
        --shared Type wires a concrete parameterless source class into one or more
        simple primary constructors. Add --create to generate a new public class
        beside the first target in its namespace. Give an unused simple name.
        Omit --create if the class already exists. Each method or constructor block
        gets one local initialized just before its first targeted construction.
        The local and new parameters use camel case. Use the parameter directly in
        the class body. Choose direct local declarations or return statements only.
        Conditional construction, existing name conflicts, optional parameters,
        overloads and indirect arguments require review. Include the entire scope
        with --root DIR before the mode when needed.

        --context shows the factory block count and up to eight planned factory
        calls with their updated line numbers. It also shows methods calling multiple
        targets and selected method group references. Larger callers use excerpts.
        It prints the planned source of the generated class and target files up
        to 12,000 characters total. Large files are omitted. Use inspect for details.
        It also samples up to eight other calls and twelve lines showing how
        members of result types are used, including receiver field initializers.
        Short repeated static helpers share a 1,200-character allowance. Examples
        come from the original compilation and may use other instances of a result
        type. Use callers for a full lookup. Omit --context to exclude source text.

        With --context, add --test-usage followed by one or two distinct string
        inputs before --root or the mode. These are literal values such as CLI
        command names. The first matching invocation in a test method is shown
        with nearby setup, up to 1,600 characters per input. The first fixture
        can include up to 512 characters of setup and teardown methods. One short
        static helper class may be shown up to 2,400 characters. Parameterized tests
        include the parameter list and up to four case attributes within 512
        characters. Match arguments by position when reusing a call. Data from an
        external provider is named only. Omitted data or missing matches are
        reported. This option reads the original C# scope and never runs tests.

        After --test-usage, optionally add --fixture CLASS ENV_KEY to generate a
        new test class alongside the matching CLI helper. All requested inputs
        must resolve to the same top-level static helper with a visible static
        string CliPath property. Use an unused class name. The variable name accepts
        ASCII letters, underscores and digits after the first character. Supply
        only the variable name. Existing test files stay intact.

        The class contains no tests. Add your framework import and replace // Tests.
        Await InDirectory with an async callback taking the temporary folder path.
        Await Run with that path, a value or null to unset, the expected exit code
        and the CLI arguments. Run sets the variable only on the child, checks the
        exit code and returns both streams. The helper can launch a managed DLL or
        an executable. EditBear plans and verifies the new source with the shared
        dependency. It never executes the generated code.

        For process settings keep every CLI argument including the final mode,
        even on errors. For a file-size limit measure real outputs, test equality
        and an oversized later item in the same request, and check that neither
        file was written. Include an encoded extraction with a preamble at one
        byte below its measured size and a malformed setting in preview. Check
        the original bytes and the reported setting name.

        Positions start at 1. Omit --position to append. When the constructor has
        one /// <param> line per parameter in order, the new entry is empty by
        default. Use --param-doc with one nonblank line of plain text to fill it.
        EditBear escapes XML characters and refuses the request if that ordered
        layout is missing. Without --param-doc, undocumented constructors stay
        undocumented.
        Add a field and a constructor parameter. At every bound call, including
        aliases and target-typed new, forward a parameter, field or local, or one
        readable instance property on it. The getter runs once per construction.
        Method calls, ref returns and longer member chains are refused. The value
        must be compatible at every site. Qualify types with their namespace when
        needed. Choose a resolvable dependency and one concrete C# class with at
        most one simple constructor.
        Include all callers in the current directory or --root. Use --preview for
        paths only. For a class-only edit use edit File.cs --add-dependency IClock --apply.
        """;
}
