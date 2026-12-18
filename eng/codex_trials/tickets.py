"""Small offline .NET services for paired Codex runs. All source inputs are synthetic."""

from dataclasses import dataclass, field
from functools import partial
from textwrap import dedent

PROJECT = """<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
    <UseSharedCompilation>false</UseSharedCompilation>
    <DebugType>none</DebugType>
    <RestoreSources>$(MSBuildProjectDirectory)</RestoreSources>
    <NuGetAudit>false</NuGetAudit>
  </PropertyGroup>
</Project>
"""


@dataclass
class Ticket:
    request: str
    before: dict[str, str]
    reference: dict[str, str]
    probe: str
    mutants: list[dict[str, str]] = field(default_factory=list)

    @property
    def changed(self):
        return {path for path, text in self.reference.items() if self.before.get(path) != text}


def cs(text, imports=""):
    header = dedent(imports).strip() + "\n\n" if imports else ""
    return header + "namespace Dispatch;\n\n" + dedent(text).strip() + "\n"


def cancellation():
    request = """Parcel reconciliation drops cancellation before contacting the carrier.
Starting at RemoteTracking.FindAsync(string), pass the entry point's existing CancellationToken
all the way down to the carrier instead of CancellationToken.None. Add a required trailing
CancellationToken cancellationToken to the affected methods and contracts that lack one.
Follow all paths including cache misses, fallbacks and calls through interfaces. Keep the
entry points, the numeric overload, cache hits, labels and unrelated APIs unchanged.
Do not add fallback tokens or overloads. The transport owns cancellation behavior."""

    imports = """using System.Threading;
using System.Threading.Tasks;"""

    def files(fixed):
        append = ", CancellationToken cancellationToken" if fixed else ""
        forward = ", cancellationToken" if fixed else ""
        named = ", cancellationToken: cancellationToken" if fixed else ""
        token = "cancellationToken" if fixed else "CancellationToken.None"
        return {
            "Dispatch.csproj": PROJECT,
            "Tracking/ICarrier.cs": cs("""
                public interface ICarrier
                {
                    Task<string> ReadAsync(string barcode, CancellationToken request);
                }
            """, imports),
            "Tracking/ITracking.cs": cs("""
                public interface ITracking
                {
                    Task<string> FindAsync(string barcode%s);
                    Task<string> FindAsync(int warehouse);
                }
            """ % append, imports),
            "Tracking/RemoteTracking.cs": cs("""
                public class RemoteTracking(ICarrier carrier) : ITracking
                {
                    public Task<string> FindAsync(string barcode%s)
                    {
                        return carrier.ReadAsync(barcode.Trim(), %s);
                    }

                    public Task<string> FindAsync(int warehouse) => Task.FromResult($"depot-{warehouse}");
                }
            """ % (append, token), imports),
            "Tracking/CachedTracking.cs": cs("""
                public class CachedTracking(ITracking next) : ITracking
                {
                    public Task<string> FindAsync(string barcode%s)
                    {
                        // Local scans must stay available while offline
                        if (barcode == "LOCAL")
                        {
                            return Task.FromResult("on site");
                        }

                        return next.FindAsync(barcode: barcode%s);
                    }

                    public Task<string> FindAsync(int warehouse) => next.FindAsync(warehouse);
                }
            """ % (append, named), imports),
            "Routing/IManifest.cs": cs("""
                public interface IManifest
                {
                    Task<string> DescribeAsync(string primary, string backup%s);
                }
            """ % append, imports),
            "Routing/Manifest.cs": cs("""
                public class Manifest(ITracking tracking) : IManifest
                {
                    public async Task<string> DescribeAsync(string primary, string backup%s)
                    {
                        var result = await tracking.FindAsync(primary%s);
                        if (result.Length == 0)
                        {
                            return await LookupBackupAsync(backup%s);
                        }

                        return result;
                    }

                    private Task<string> LookupBackupAsync(string value%s)
                    {
                        return tracking.FindAsync(value%s);
                    }
                }
            """ % (append, forward, forward, append, forward), imports),
            "Routing/SortingDesk.cs": cs("""
                public class SortingDesk(IManifest manifest, RemoteTracking direct)
                {
                    public Task<string> ReviewAsync(string receipt, CancellationToken stopping)
                    {
                        return manifest.DescribeAsync(backup: "manual", primary: receipt%s);
                    }

                    public Task<string> RushAsync(string receipt, CancellationToken ct)
                    {
                        return direct.FindAsync(receipt%s);
                    }

                    public Task<string> LocalAsync(int warehouse) => direct.FindAsync(warehouse);
                }
            """ % (", cancellationToken: stopping" if fixed else "", ", ct" if fixed else ""), imports),
            "Routing/Returns.cs": cs("""
                public class Returns(Manifest manifest)
                {
                    public async Task<string> PrintAsync(string barcode, CancellationToken abort)
                    {
                        var detail = await manifest.DescribeAsync(barcode, "returns"%s);
                        return "RETURN " + detail;
                    }
                }
            """ % (", abort" if fixed else ""), imports),
            "Archive/ArchiveSearch.cs": cs("""
                public class ArchiveSearch
                {
                    public Task<string> FindAsync(string barcode) => Task.FromResult("archive-" + barcode);
                    public Task<string> DescribeAsync(string first, string second) => FindAsync(first + second);
                }
            """, imports),
        }

    probe = """
        using System;
        using System.Linq;
        using System.Threading;
        using System.Threading.Tasks;
        using Dispatch;

        internal class Probe : ICarrier
        {
            public CancellationToken Expected { get; set; }
            public int Count { get; set; }

            public Task<string> ReadAsync(string barcode, CancellationToken request)
            {
                Need(request == Expected);
                Count++;
                request.ThrowIfCancellationRequested();
                return Task.FromResult(barcode == "-" ? "" : barcode);
            }

            public static async Task Main()
            {
                using var source = new CancellationTokenSource();
                var token = source.Token;
                var carrier = new Probe { Expected = token };
                var remote = new RemoteTracking(carrier);
                ITracking tracking = new CachedTracking(remote);
                var manifest = new Manifest(tracking);
                var desk = new SortingDesk(manifest, remote);
                var returns = new Returns(manifest);
                Need(await desk.ReviewAsync("  A ", token) == "A");
                Need(await desk.ReviewAsync("-", token) == "manual");
                Need(await returns.PrintAsync("-", token) == "RETURN returns");
                Need(await desk.RushAsync("  B", token) == "B");
                Need(await desk.LocalAsync(42) == "depot-42" && carrier.Count == 6);
                source.Cancel();
                Need(await desk.ReviewAsync("LOCAL", token) == "on site" && carrier.Count == 6);
                try
                {
                    await desk.ReviewAsync("order", token);
                    throw new Exception("Lost cancellation");
                }
                catch (OperationCanceledException error)
                {
                    Need(error.CancellationToken == token && carrier.Count == 7);
                }

                foreach (var type in new[] { typeof(ITracking), typeof(RemoteTracking), typeof(CachedTracking),
                                             typeof(IManifest), typeof(Manifest) })
                {
                    var name = type == typeof(IManifest) || type == typeof(Manifest) ? "DescribeAsync" : "FindAsync";
                    var method = type.GetMethods().Single(m => m.Name == name && m.GetParameters()[0].ParameterType == typeof(string));
                    var parameter = method.GetParameters().Last();
                    Need(parameter.ParameterType == typeof(CancellationToken) && parameter.Name == "cancellationToken" && !parameter.IsOptional);
                }
            }

            private static void Need(bool ok)
            {
                if (!ok)
                {
                    throw new Exception("Cancellation or routing changed");
                }
            }
        }
    """
    return Ticket(request, files(False), files(True), dedent(probe))


def options():
    request = """Finish the label printing API migration. Replace LabelPrinter.Render's trailing
arguments starting at includeReturn with one required PrintOptions options parameter.
Create Printing/PrintOptions.cs as a public class with mutable PascalCase properties.
Keep the consignment parameter separate. Preserve every default, omitted argument,
call result and side-effect order, including named arguments. Update every caller,
including internal reprints, and remove the old signature. Leave AuditPrinter alone."""

    writer = """
        public class LabelPrinter
        {
            public string Render(
                string consignment,
                bool includeReturn = false,
                int copies = 1,
                string stock = "plain",
                string note = "")
            {
                if (copies < 1)
                {
                    throw new System.ArgumentOutOfRangeException("copies");
                }

                var prefix = includeReturn ? "RETURN" : "OUT";
                return $"{prefix}|{consignment}|{copies}|{stock}|{note}";
            }

            public string Reprint(string id) => Render(id, copies: 2);
        }
    """
    header = writer[writer.index("string consignment,"):writer.index('string note = ""') + len('string note = ""')]
    grouped = writer.replace(header, "string consignment, PrintOptions options")
    grouped = grouped.replace("copies <", "options.Copies <").replace("= includeReturn", "= options.IncludeReturn")
    grouped = grouped.replace("{copies}|{stock}|{note}", "{options.Copies}|{options.Stock}|{options.Note}")
    grouped = grouped.replace("copies: 2", "new PrintOptions { Copies = 2 }")
    order = """
        public class PackStation(LabelPrinter printer)
        {
            public string Events { get; private set; } = "";

            public string Sample(string id)
            {
                return printer.Render(id, note: Mark("gift"), stock: Mark("card"), includeReturn: true);
            }

            private string Mark(string text)
            {
                Events += text + "|";
                return text;
            }
        }
    """
    front = """
        public class Dispensary(LabelPrinter printer, AuditPrinter audit)
        {
            public string Single(string id) => printer.Render(id);

            public string Returns(string id) => printer.Render(id, true, 3, "fold", "fragile");

            public string Log(string id) => audit.Render(id, true, 2);
        }
    """
    before = {
        "Dispatch.csproj": PROJECT,
        "Printing/LabelPrinter.cs": cs(writer),
        "Printing/PackStation.cs": cs(order),
        "Printing/Dispensary.cs": cs(front),
        "Printing/AuditPrinter.cs": cs("""
            public class AuditPrinter
            {
                public string Render(string consignment, bool includeReturn, int copies)
                    => $"{consignment}/{includeReturn}/{copies}";
            }
        """),
    }
    expected = {**before,
        "Printing/PrintOptions.cs": cs("""
            public class PrintOptions
            {
                public bool IncludeReturn { get; set; }
                public int Copies { get; set; } = 1;
                public string Stock { get; set; } = "plain";
                public string Note { get; set; } = "";
            }
        """),
        "Printing/LabelPrinter.cs": cs(grouped),
        "Printing/PackStation.cs": cs(order.replace('note: Mark("gift"), stock: Mark("card"), includeReturn: true',
            'new PrintOptions { Note = Mark("gift"), Stock = Mark("card"), IncludeReturn = true }')),
        "Printing/Dispensary.cs": cs(front.replace("printer.Render(id)", "printer.Render(id, new PrintOptions())")
            .replace('id, true, 3, "fold", "fragile"', 'id, new PrintOptions { IncludeReturn = true, Copies = 3, Stock = "fold", Note = "fragile" }')),
    }
    probe = """
        var p = new LabelPrinter();
        var sample = new PackStation(p);
        var desk = new Dispensary(p, new AuditPrinter());
        Need(sample.Sample("S") == "RETURN|S|1|card|gift" && sample.Events == "gift|card|");
        Need(desk.Single("A") == "OUT|A|1|plain|");
        Need(desk.Returns("B") == "RETURN|B|3|fold|fragile");
        Need(desk.Log("X") == "X/True/2");
        Need(p.Reprint("Y") == "OUT|Y|2|plain|");
        var defaults = new PrintOptions();
        Need(!defaults.IncludeReturn && defaults.Copies == 1 && defaults.Stock == "plain" && defaults.Note == "");
        defaults.Stock = "blue";
        defaults.IncludeReturn = true;
        defaults.Copies = 4;
        defaults.Note = "box";
        Need(p.Render("Z", defaults) == "RETURN|Z|4|blue|box");
        var api = typeof(LabelPrinter).GetMethods().Single(m => m.Name == "Render").GetParameters();
        Need(api.Length == 2 && api[0].Name == "consignment" && api[1].Name == "options" && !api[1].IsOptional);
        Need(typeof(PrintOptions).IsClass && typeof(PrintOptions).GetProperties().Length == 4);
        defaults.Copies = 0;
        try
        {
            p.Render("", defaults);
            throw new Exception("Invalid copy count accepted");
        }
        catch (ArgumentOutOfRangeException error)
        {
            Need(error.ParamName == "copies");
        }
    """
    return Ticket(request, before, expected, checks(probe))


def checks(body):
    return """using Dispatch;
using System;
using System.Linq;

static void Need(bool valid)
{
    if (!valid)
    {
        throw new Exception("Unexpected behavior");
    }
}

""" + dedent(body)


def customs():
    request = """Customs exports drop insurance details. Add three public read/write properties to
both Parcel and ParcelRecord: decimal InsuredValue, string? CurrencyCode and bool SignatureRequired.
The Parcel holds major units, while the record holds minor units, exactly 100 per major unit.
Update both import and export paths including the batch feeds. Preserve fractional values without
rounding, null currency codes, tracking numbers and existing transformations. Leave audit rows alone."""

    parcel = """
        public class Parcel
        {
            public int Id { get; set; }
            public string Tracking { get; set; } = "";
        }
    """
    record = parcel.replace("class Parcel", "class ParcelRecord").replace("Tracking", "Reference")
    added = """
            public decimal InsuredValue { get; set; }
            public string? CurrencyCode { get; set; }
            public bool SignatureRequired { get; set; }
    """
    before = {"Dispatch.csproj": PROJECT, "Customs/Parcel.cs": cs(parcel), "Customs/ParcelRecord.cs": cs(record),
              "Customs/AuditRow.cs": cs("""
                public class AuditRow
                {
                    public string Reference { get; set; } = "";
                }
              """)}
    expected = {**before,
                "Customs/Parcel.cs": cs(parcel.replace("\n        }", added + "    }")),
                "Customs/ParcelRecord.cs": cs(record.replace("\n        }", added + "    }"))}
    for mapper, source, target, arg, original, factor in [
        ("Outbound", "Parcel", "ParcelRecord", "parcel", "Id = parcel.Id, Reference = parcel.Tracking.Trim()", "*"),
        ("Inbound", "ParcelRecord", "Parcel", "row", "Id = row.Id, Tracking = row.Reference", "/"),
        ("ManifestFeed", "Parcel", "ParcelRecord", "value", "Reference = value.Tracking, Id = value.Id", "*"),
        ("ClaimReader", "ParcelRecord", "Parcel", "record", "Tracking = record.Reference.Trim(), Id = record.Id", "/"),
    ]:
        path = "Customs/" + mapper + ".cs"
        before[path] = cs(f"""
            public static class {mapper}
            {{
                public static {target} Convert({source} {arg}) => new {target}
                {{
                    {original}
                }};
            }}
        """)
        updates = (f"{original}, InsuredValue = {arg}.InsuredValue {factor} 100m, "
                   f"CurrencyCode = {arg}.CurrencyCode, SignatureRequired = {arg}.SignatureRequired")
        expected[path] = before[path].replace(original, updates)
    probe = """
        foreach (var amount in new[] { 0m, 12.3456m, -3.352m, 79870000000000.125m })
        {
            foreach (var code in new string?[] { null, "", "JPY", "EUR" })
            {
                var item = new Parcel { Id = 7, Tracking = " t-2 ", CurrencyCode = code, InsuredValue = amount, SignatureRequired = code != null };
                var single = Outbound.Convert(item);
                var batch = ManifestFeed.Convert(item);
                Need(single.Reference == "t-2" && batch.Reference == " t-2 ");
                foreach (var dto in new[] { single, batch })
                {
                    Need(dto.Id == 7 && dto.CurrencyCode == code && dto.SignatureRequired == item.SignatureRequired);
                    Need(dto.InsuredValue == amount * 100m);
                    var one = Inbound.Convert(dto);
                    var many = ClaimReader.Convert(dto);
                    Need(one.Tracking == dto.Reference && many.Tracking == "t-2");
                    foreach (var mapped in new[] { one, many })
                    {
                        Need(mapped.Id == 7 && mapped.InsuredValue == amount && mapped.CurrencyCode == code);
                        Need(mapped.SignatureRequired == item.SignatureRequired);
                    }
                }
            }
        }
        var fresh = new ParcelRecord();
        Need(fresh.CurrencyCode == null && !fresh.SignatureRequired && fresh.InsuredValue == 0m);
    """
    return Ticket(request, before, expected, checks(probe))


def reader():
    request = """Rename every Get-prefixed method declared by IRouteReader to Read with the same
suffix. Migrate the implementations, interface and concrete calls, delegates and nameof uses.
Preserve the wire-format strings and the separate LegacyRates API even when it has the same method
names. Do not add compatibility wrappers. The existing route results and report formatting must not change."""

    def source(prefix):
        members = [
            ("string", "Region", "string postcode", 'postcode[..2].ToUpperInvariant()', '"NA"'),
            ("int", "Surcharge", "int stops", "stops > 3 ? 7 : 0", "0"),
            ("bool", "Weekend", "int day", "day == 6 || day == 7", "false"),
            ("string", "Lane", "string origin, string destination", 'origin + "-" + destination', '"hold"'),
            ("int", "Priority", "bool express", "express ? 1 : 9", "10"),
            ("int", "Eta", "int legs, int delay", "legs * 5 + delay", "-1"),
        ]
        files = {"Dispatch.csproj": PROJECT}
        for index, owner in enumerate(("IRouteReader", "StandardRates", "OfflineRates")):
            kind = "interface " + owner if not index else "class " + owner + " : IRouteReader"
            lines = []
            for result, suffix, args, normal, fallback in members:
                signature = f"{result} {prefix}{suffix}({args})"
                if not index:
                    lines.append(signature + ";")
                else:
                    lines.append(f"public {signature} => {normal if index == 1 else fallback};")
            body = "\n    ".join(lines)
            files[f"Rates/{owner}.cs"] = cs(f"public {kind}\n{{\n    {body}\n}}")
        files["Rates/LegacyRates.cs"] = cs("""
            public class LegacyRates
            {
                public string GetRegion(string postcode) => "old-" + postcode;
                public int GetSurcharge(int stops) => stops * 2;
            }
        """)
        files["Rates/RouteBoard.cs"] = cs(f"""
            public class RouteBoard(IRouteReader current, LegacyRates previous)
            {{
                public string Show(string zone, string destination, int stops)
                {{
                    var region = current.{prefix}Region(zone);
                    var route = current.{prefix}Lane(region, destination);
                    var increase = current.{prefix}Surcharge(stops) - previous.GetSurcharge(stops);
                    return $"{{route}}:{{increase}}:{{previous.GetRegion(zone)}}";
                }}

                // GetRegion is also the stored field name
                public string WireName => "GetRegion";
                public string CurrentMember => nameof(IRouteReader.{prefix}Region);
            }}
        """)
        files["Rates/RouteSchedule.cs"] = cs(f"""
            public class RouteSchedule(StandardRates primary, OfflineRates backup)
            {{
                public System.Func<int, bool> WeekendRule() => primary.{prefix}Weekend;
                public System.Func<int, int> PreviewRule() => backup.{prefix}Surcharge;

                public int Rank(bool express, bool offline)
                {{
                    if (offline)
                    {{
                        return backup.{prefix}Priority(express);
                    }}

                    return primary.{prefix}Priority(express);
                }}
            }}
        """)
        files["Rates/RouteChecks.cs"] = cs(f"""
            public static class RouteChecks
            {{
                public static int Duration(IRouteReader? reader, int legs)
                    => reader?.{prefix}Eta(delay: 2, legs: legs) ?? -1;

                public static string Format(StandardRates normal, string postcode)
                    => normal.{prefix}Lane(normal.{prefix}Region(postcode), "HUB");
            }}
        """)
        return files

    probe = """
        var normal = new StandardRates();
        var backup = new OfflineRates();
        var board = new RouteBoard(normal, new LegacyRates());
        Need(board.Show("az5", "SEA", 4) == "AZ-SEA:-1:old-az5");
        Need(board.CurrentMember == "ReadRegion" && board.WireName == "GetRegion");
        var plan = new RouteSchedule(normal, backup);
        Need(plan.WeekendRule()(7) && !plan.WeekendRule()(2) && plan.PreviewRule()(4) == 0);
        Need(plan.Rank(true, true) == 10 && plan.Rank(true, false) == 1 && plan.Rank(false, false) == 9);
        Need(RouteChecks.Duration(normal, 3) == 17 && RouteChecks.Duration(null, 12) == -1);
        Need(RouteChecks.Format(normal, "bu6") == "BU-HUB");
        Need(backup.ReadRegion("az5") == "NA" && !backup.ReadWeekend(7));
        Need(backup.ReadLane("a","b") == "hold" && backup.ReadEta(1, 2) == -1);
        foreach (var type in new[] { typeof(IRouteReader), typeof(StandardRates), typeof(OfflineRates) })
        {
            var declarations = type.GetMethods().Where(m => m.DeclaringType == type).Select(m => m.Name).Order();
            Need(declarations.SequenceEqual(new[] { "ReadEta", "ReadLane", "ReadPriority", "ReadRegion", "ReadSurcharge", "ReadWeekend" }));
        }
    """
    return Ticket(request, source("Get"), source("Read"), checks(probe))


def retry():
    request = """The legacy VB carrier connector sometimes retries immediately after throttling.
Fix RetryPolicy.DelaySeconds(Integer, Integer, Integer?) so both 429 and 503 honor a positive
Retry-After, capped at 900 seconds. For absent or non-positive values, keep exponential
backoff starting at 2 seconds for attempt zero. Clamp negative attempts to zero and cap
the fallback at 120 seconds even at Integer.MaxValue. Preserve all other statuses,
the string overload and the separate webhook policy. Keep Option Strict On."""
    header = """Option Strict On

Namespace Legacy
    Public Class RetryPolicy
        Public Function DelaySeconds(status As Integer, attempt As Integer, retryAfter As Integer?) As Integer
            If status <> 429 AndAlso status <> 503 Then
                Return If(status = 408, 10, 0)
            End If

"""
    old = """            If status = 429 AndAlso retryAfter.HasValue Then
                Return Math.Min(900, retryAfter.Value)
            End If

            Return Math.Min(120, 2 << Math.Max(0, attempt))
"""
    new = """            If retryAfter.GetValueOrDefault() > 0 Then
                Return Math.Min(900, retryAfter.Value)
            End If

            Return Math.Min(120, 2 << Math.Clamp(attempt, 0, 6))
"""
    tail = """        End Function

        Public Function DelaySeconds(status As String) As Integer
            ' The old carrier uses status words even for 503
            Return If(status = "busy", 45, 0)
        End Function
    End Class
End Namespace
"""
    project = PROJECT.replace("<Nullable>enable</Nullable>", "<OptionStrict>On</OptionStrict>\n    <RootNamespace></RootNamespace>")
    path = "Carriers/RetryPolicy.vb"
    before = {
        "Dispatch.vbproj": project, path: header + old + tail,
        "Webhooks/RetryPolicy.vb": """Option Strict On

Namespace Legacy.Webhooks
    Public Class RetryPolicy
        Public Function DelaySeconds(status As Integer, attempt As Integer, retryAfter As Integer?) As Integer
            Return If(status = 503, 15, 120)
        End Function
    End Class
End Namespace
""",
        "Carriers/Transfer.vb": """Option Strict On

Namespace Legacy
    Public Class Transfer
        Public Function Plan(status As Integer, attempt As Integer, hint As Integer?) As TimeSpan
            Dim policy = New RetryPolicy()
            Dim delay = policy.DelaySeconds(status, attempt, hint)
            Return TimeSpan.FromSeconds(delay)
        End Function
    End Class
End Namespace
""",
    }
    expected = {**before, path: header + new + tail}
    probe = checks("""
        var policy = new Legacy.RetryPolicy();
        var jobs = new Legacy.Transfer();
        foreach (var code in new[] { 429, 503 })
        {
            foreach (var attempt in new[] { int.MinValue, -1, 0, 1, 3, 5, 6, 7, 30, 31, 32, int.MaxValue })
            {
                var fallback = Math.Min(120, 2 * Math.Pow(2, Math.Clamp(attempt, 0, 6)));
                foreach (var hint in new int?[] { null, -50, 0, 1, 899, 900, int.MaxValue })
                {
                    var expected = hint > 0 ? Math.Min(900, hint.Value) : fallback;
                    Need(policy.DelaySeconds(code, attempt, hint) == expected);
                    Need(jobs.Plan(code, attempt, hint).TotalSeconds == expected);
                }
            }
        }
        Need(policy.DelaySeconds("busy") == 45 && policy.DelaySeconds("503") == 0);
        Need(policy.DelaySeconds(408, 30, 1) == 10 && policy.DelaySeconds(500, 0, 20) == 0);
        Need(policy.DelaySeconds(200, 0, 0) == 0);
    """).replace("using Dispatch;", "using Legacy;")
    return Ticket(request, before, expected, probe)


def billing():
    request = """Fix rounding in the invoice settlement code. For invoice lines, sum the raw
signed decimal amounts after applying each quantity, then round the total to two places
using midpoint away from zero. Refunds must work symmetrically. Keep the legacy decimal
overload and the tax estimator unchanged. Extend the existing BillingExamples.Run checks
to cover a positive midpoint, a negative midpoint and a split invoice that would fail if
lines were rounded separately. Use the existing assertion helper, no extra packages."""
    path = "Billing/Settlement.cs"
    examples = "Billing/BillingExamples.cs"
    buggy = """
        public static class Settlement
        {
            public static decimal Total(IEnumerable<Line> lines)
            {
                var subtotal = 0m;
                foreach (var line in lines)
                {
                    subtotal += Math.Round(line.UnitPrice * line.Units, 2);
                }

                return subtotal;
            }

            // Used by the legacy nightly export
            public static decimal Total(decimal amount) => Math.Round(amount, 2);
        }
    """
    fixed = buggy.replace("Math.Round(line.UnitPrice * line.Units, 2)", "line.UnitPrice * line.Units")
    fixed = fixed.replace("return subtotal;", "return Math.Round(subtotal, 2, MidpointRounding.AwayFromZero);")
    tests = """
        public static class BillingExamples
        {
            public static void Run()
            {
                Equal(30m, Settlement.Total(new[] { new Line(10m, 3) }));
                Equal(0m, Settlement.Total(Array.Empty<Line>()));
            }

            private static void Equal(decimal expected, decimal actual)
            {
                if (actual != expected)
                {
                    throw new InvalidOperationException($"Expected {expected}, got {actual}");
                }
            }
        }
    """
    extra = """
                Equal(2.35m, Settlement.Total(new[] { new Line(2.345m, 1) }));
                Equal(-2.35m, Settlement.Total(new[] { new Line(-2.345m, 1) }));
                Equal(0.01m, Settlement.Total(new[] { new Line(0.004m, 1), new Line(0.004m, 1) }));"""
    imports = "using System;\nusing System.Collections.Generic;"
    before = {
        "Dispatch.csproj": PROJECT,
        path: cs(buggy, imports), examples: cs(tests, "using System;"),
        "Billing/Line.cs": cs("public record Line(decimal UnitPrice, int Units);"),
        "Billing/TaxEstimator.cs": cs("""
            public static class TaxEstimator
            {
                public static decimal Estimate(decimal amount) => System.Math.Round(amount * 0.2m, 2);
            }
        """),
    }
    anchor = "Equal(0m, Settlement.Total(Array.Empty<Line>()));"
    expected = {**before, path: cs(fixed, imports), examples: cs(tests.replace(anchor, anchor + extra), "using System;")}
    probe = checks("""
        BillingExamples.Run();
        Need(Settlement.Total(1.125m) == 1.12m);
        Need(TaxEstimator.Estimate(5.625m) == 1.12m);
        Need(Settlement.Total(Array.Empty<Line>()) == 0m);
        foreach (var sign in new[] { 1, -1 })
        {
            for (var i = 0; i <= 102; i++)
            {
                var amount = sign * i / 1000m;
                var sample = new[] { new Line(amount, 3), new Line(0.001m, -1), new Line(0.004m, sign) };
                Need(Settlement.Total(sample) == Math.Round(amount * 3m - 0.001m + sign * 0.004m, 2, MidpointRounding.AwayFromZero));
            }
        }
    """)
    # A passing example that cannot detect its stated defect is not a regression test.
    rounding = "Math.Round(subtotal, 2, MidpointRounding.AwayFromZero)"
    mutants = [fixed.replace(rounding, f"Math.Round(subtotal, 2, subtotal {op} 0m ? MidpointRounding.ToEven : MidpointRounding.AwayFromZero)")
               for op in (">", "<")]
    mutants.append(fixed.replace("line.UnitPrice * line.Units;", "Math.Round(line.UnitPrice * line.Units, 2, MidpointRounding.AwayFromZero);"))
    return Ticket(request, before, expected, probe, [{path: cs(code, imports)} for code in mutants])


def exclusions():
    """Replay the policy from EditBear change 705dd12 on a separate source search implementation."""
    request = """Add --exclude-tests to all four commands in the source search library.
Accept the flag anywhere after the verb, including in --next batches. Apply it to every name.
When scanning a directory, skip test directories and directories containing only test projects
before reading their sources. A test directory or project stem has a final dot-separated segment
Test, Tests, UnitTest or UnitTests, ignoring case. A mixed directory with a production .csproj
or .vbproj must stay. Skip source stems ending in Test or Tests with that casing, like TaxTests.vb,
but keep Contest.cs. A file explicitly named as the search root is always included.
Retain default behavior, result ordering and the existing public API. Keep all changes in
SourceSearch.cs and SourceCatalog.cs."""
    query = """using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Dispatch;

public static class SourceSearch
{
    public static IReadOnlyList<string> Run(params string[] args)
    {
        if (args.Length < 2 || args[0] is not ("find" or "references" or "callers" or "definitions"))
        {
            throw new ArgumentException("Supply a command and a name");
        }

        var hasRoot = args.Length > 2 && args[2] != "--next";
        var root = hasRoot ? args[2] : ".";
        var names = new List<string> { args[1] };
        for (var i = hasRoot ? 3 : 2; i < args.Length; i += 2)
        {
            if (args[i] != "--next" || i + 1 == args.Length)
            {
                throw new ArgumentException("Expected --next and a name");
            }

            names.Add(args[i + 1]);
        }

        var paths = SourceCatalog.Files(root).Order(StringComparer.Ordinal).ToList();
        var result = new List<string>();
        foreach (var name in names)
        {
            foreach (var path in paths)
            {
                if (LineMatcher.Contains(path, args[0], name))
                {
                    result.Add(name + " " + Path.GetFileName(path));
                }
            }
        }

        return result;
    }
}
"""
    tree = """using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;

namespace Dispatch;

internal static class SourceCatalog
{
    internal static IEnumerable<string> Files(string root)
    {
        if (File.Exists(root))
        {
            yield return root;
            yield break;
        }

        foreach (var path in Directory.EnumerateFiles(root))
        {
            if (Path.GetExtension(path) is ".cs" or ".vb")
            {
                yield return path;
            }
        }

        foreach (var directory in Directory.EnumerateDirectories(root))
        {
            if (Path.GetFileName(directory) is "bin" or "obj")
            {
                continue;
            }

            foreach (var path in Files(directory))
            {
                yield return path;
            }
        }
    }
}
"""
    matcher = """using System.IO;
using System.Text;

namespace Dispatch;

internal static class LineMatcher
{
    private static readonly Encoding Utf8 = new UTF8Encoding(false, true);

    internal static bool Contains(string path, string verb, string name)
    {
        foreach (var line in File.ReadLines(path, Utf8))
        {
            if (!line.Contains(name))
            {
                continue;
            }

            var definition = line.Contains("void " + name) || line.Contains("Sub " + name);
            if (verb == "find" || (verb == "definitions") == definition && verb != "callers"
                || verb == "callers" && !definition && line.Contains(name + "("))
            {
                return true;
            }
        }

        return false;
    }
}
"""
    code = """        var leaf = Path.GetFileName(Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar));
        if (exclude)
        {
            var projects = Directory.EnumerateFiles(root)
                .Where(path => Path.GetExtension(path) is ".csproj" or ".vbproj").ToList();
            if (IsTest(leaf) || projects.Count > 0 && projects.All(p => IsTest(Path.GetFileNameWithoutExtension(p))))
            {
                yield break;
            }
        }

"""
    policy = """    private static bool IsTest(string stem)
    {
        return stem.Split('.').Last().ToUpperInvariant() is "TEST" or "TESTS" or "UNITTEST" or "UNITTESTS";
    }

"""
    filter_file = """            var stem = Path.GetFileNameWithoutExtension(path);
            if (exclude && (stem.EndsWith("Test", StringComparison.Ordinal) || stem.EndsWith("Tests", StringComparison.Ordinal)))
            {
                continue;
            }

"""
    fixed = tree.replace("    internal static IEnumerable", policy + "    internal static IEnumerable")
    fixed = fixed.replace("Files(string root)", "Files(string root, bool exclude)").replace("Files(directory)", "Files(directory, exclude)")
    fixed = fixed.replace("        foreach (var path in Directory", code + "        foreach (var path in Directory")
    fixed = fixed.replace("            if (Path.GetExtension", filter_file + "            if (Path.GetExtension")
    parse = """        var exclude = args.Skip(1).Contains("--exclude-tests");
        if (exclude)
        {
            args = args.Where((a, i) => i == 0 || a != "--exclude-tests").ToArray();
        }

"""
    updated = query.replace("        if (args.Length", parse + "        if (args.Length")
    updated = updated.replace("SourceCatalog.Files(root)", "SourceCatalog.Files(root, exclude)")
    before = {"Dispatch.csproj": PROJECT, "SourceCatalog.cs": tree, "SourceSearch.cs": query, "LineMatcher.cs": matcher}
    after = {**before, "SourceSearch.cs": updated, "SourceCatalog.cs": fixed}
    probe = checks("""
        const string example = "public void Read() { }\\npublic void Save() { }\\nRead();\\nSave();";
        var root = System.IO.Directory.CreateDirectory("scan").FullName;
        string Put(string name, string content = example)
        {
            var path = System.IO.Path.Combine(root, name);
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            System.IO.File.WriteAllText(path, content);
            return path;
        }
        Put("Catalog.csproj");
        Put("Catalog.Tests.vbproj");
        Put("Contest.cs");
        Put("CatalogTest.cs");
        var explicitFile = Put("Payments.unitTests/TaxTests.vb");
        Put("Payments.unitTests/MustSkip.cs");
        Put("tests/Another.cs");
        Put("Ship.Test/ByName.cs");
        Put("Client.UnitTest/Again.vb");
        Put("Team/Carrier.tests.vbproj");
        Put("Team/Hidden.vb");
        Put("Spec/Ship.Test.csproj");
        Put("Spec/Detail.cs");
        Put("Prefix/NotUnitTests/Included.vb");
        Put("Dispatch.Tests.More/Inside.cs");
        Put("TestHelpers/Retained.cs");
        Put("TestHelpers/UnitTests.cs");
        Put("bin/Build.cs");
        foreach (var cmd in new[] { "find", "references", "callers", "definitions" })
        {
            var plain = SourceSearch.Run(cmd, "Read", root, "--next", "Save");
            Need(plain.Count == 26);
            var expected = new[] { "Read", "Save" }.SelectMany(n => new[] { "Contest.cs", "Inside.cs", "Included.vb", "Retained.cs" }
                .Select(f => n + " " + f));
            Need(SourceSearch.Run(cmd, "Read", root, "--exclude-tests", "--next", "Save").SequenceEqual(expected));
            Need(SourceSearch.Run(cmd, "--exclude-tests", "Read", root, "--next", "Save").SequenceEqual(expected));
            Need(SourceSearch.Run(cmd, "Read", root, "--next", "Save", "--exclude-tests").SequenceEqual(expected));
            Need(SourceSearch.Run(cmd, "Read", explicitFile, "--exclude-tests").Single() == "Read TaxTests.vb");
        }
        var broken = Put("Spec/Unreadable.cs");
        System.IO.File.WriteAllBytes(broken, new byte[] { 255, 255, 255 });
        Need(SourceSearch.Run("find", "Read", root, "--exclude-tests").Count == 4);
        Need(SourceSearch.Run("callers", "Save", System.IO.Path.Combine(root, "tests"), "--exclude-tests").Count == 0);
    """)
    return Ticket(request, before, after, probe)


def clocks():
    """Separate scale check for a shared calendar called by a family of dispatch integrations."""
    request = """Our scheduled jobs must use the tenant's clock throughout deadline calculation.
Replace the hard-coded TimeProvider.System argument in WorkCalendar.Due(int) with a
required trailing TimeProvider clock parameter. Thread it through all affected contracts,
implementations and intermediates, passing the existing TimeProvider argument at the entry
points regardless of its name. Preserve the public entry points that already take a clock,
the string overload, the separate RetentionCalendar and existing time offsets. No optional
parameters or new overloads. Avoid unrelated edits."""

    # Each row describes a separate integration, its event, and its window in minutes.
    routes = [
        ("Sorting", "Hold", 20), ("Customs", "Review", 180), ("Label", "Reprint", 12),
        ("Packing", "Reserve", 45), ("Locker", "Deposit", 720), ("Invoice", "Settle", 90),
        ("Courier", "Collect", 60), ("Return", "Inspect", 240), ("Depot", "Release", 75),
        ("Claim", "Reopen", 1440), ("Lost", "Investigate", 360), ("Payment", "Retry", 10),
        ("Outbound", "Consolidate", 35), ("Transit", "Rescan", 40), ("Pickup", "Confirm", 15),
        ("Notification", "Resend", 5), ("Gate", "Close", 25), ("Delivery", "Reschedule", 120),
    ]

    def files(fixed):
        param = ", TimeProvider clock" if fixed else ""
        passed = ", clock" if fixed else ""
        named = ", clock: clock" if fixed else ""
        value = "clock" if fixed else "TimeProvider.System"
        app = {
            "Dispatch.csproj": PROJECT,
            "Time/IWorkCalendar.cs": cs(f"""
                public interface IWorkCalendar
                {{
                    DateTimeOffset Due(int minutes{param});
                    string Due(string label);
                }}
            """, "using System;"),
            "Time/WorkCalendar.cs": cs(f"""
                public class WorkCalendar : IWorkCalendar
                {{
                    public DateTimeOffset Due(int minutes{param}) => Calculate(minutes, {value});
                    public string Due(string label) => "next:" + label;

                    private static DateTimeOffset Calculate(int minutes, TimeProvider provider)
                    {{
                        return provider.GetUtcNow().AddMinutes(minutes);
                    }}
                }}
            """, "using System;"),
            "Time/RetentionCalendar.cs": cs("""
                public class RetentionCalendar
                {
                    public int Due(int minutes) => minutes + 60;
                }
            """),
        }
        for index, (domain, verb, minutes) in enumerate(routes):
            receiver = ("calendar", "scheduler", "deadlines")[index % 3]
            api = "IWorkCalendar" if index % 3 else "WorkCalendar"
            source = ("tenantClock", "time", "clock", "businessTime")[index % 4]
            deadline = f"{receiver}.Due({minutes} + adjustment{passed})"
            if index % 2:
                deadline = f"{receiver}.Due(minutes: adjustment + {minutes}{named})"
            app[f"Rules/{domain}Rule.cs"] = cs(f"""
                public class {domain}Rule({api} {receiver})
                {{
                    public DateTimeOffset {verb}(int adjustment{param}) => {deadline};
                    public string Display() => {receiver}.Due("{domain}");
                }}
            """, "using System;")
            policy = f"rule.{verb}(delay{passed})"
            if index % 3:
                policy = f"rule.{verb}(adjustment: delay{named})"
            app[f"Queues/{domain}Queue.cs"] = cs(f"""
                public class {domain}Queue({domain}Rule rule, RetentionCalendar archive)
                {{
                    public DateTimeOffset Schedule(int delay{param})
                    {{
                        if (delay < 0)
                        {{
                            delay = 0;
                        }}

                        return {policy};
                    }}

                    public int KeepFor(int delay) => archive.Due(delay);
                }}
            """, "using System;")
            arg = f", {source}" if fixed else ""
            app[f"Jobs/{domain}Job.cs"] = cs(f"""
                public class {domain}Job({domain}Queue queue)
                {{
                    public DateTimeOffset Run(int offset, TimeProvider {source})
                    {{
                        var deadline = queue.Schedule(offset{arg});
                        return deadline.ToUniversalTime();
                    }}
                }}
            """, "using System;")
        return app

    assertions = []
    for index, (domain, verb, minutes) in enumerate(routes):
        assertions.append(f"""
        {{
            var rule = new {domain}Rule(new WorkCalendar());
            var queue = new {domain}Queue(rule, new RetentionCalendar());
            var job = new {domain}Job(queue);
            Need(job.Run(9, frozen) == start.AddMinutes({minutes + 9}));
            Need(job.Run(-4, frozen) == start.AddMinutes({minutes}));
            Need(queue.KeepFor(7) == 67 && rule.Display() == "next:{domain}");
            Need(typeof({domain}Job).GetMethod("Run")!.GetParameters().Length == 2);
            Need(typeof({domain}Queue).GetMethod("Schedule")!.GetParameters().Last().Name == "clock");
            Need(typeof({domain}Rule).GetMethod("{verb}")!.GetParameters().Last().Name == "clock");
        }}
        """)
    probe = checks("""
        var start = new DateTimeOffset(2029, 9, 14, 23, 30, 0, TimeSpan.Zero);
        var frozen = new Frozen(start);
        IWorkCalendar calendar = new WorkCalendar();
        Need(calendar.Due(2, frozen) == start.AddMinutes(2));
    """ + "".join(assertions) + """
        foreach (var type in new[] { typeof(IWorkCalendar), typeof(WorkCalendar) })
        {
            var methods = type.GetMethods().Where(m => m.Name == "Due").ToArray();
            Need(methods.Length == 2);
            var final = methods.Single(m => m.GetParameters()[0].ParameterType == typeof(int)).GetParameters().Last();
            Need(!final.IsOptional && final.Name == "clock");
        }

        class Frozen(DateTimeOffset start) : TimeProvider
        {
            public override DateTimeOffset GetUtcNow() => start;
        }
    """)
    return Ticket(request, files(False), files(True), probe)


SERVICES = {
    "cancellation": cancellation, "options": options, "customs": customs, "reader": reader, "billing": billing
}


def dispatch(name):
    """All maintenance tasks start with the same complete dispatch library."""
    modules = {key: make() for key, make in SERVICES.items()}
    ticket = modules[name]
    baseline = {}
    for module in modules.values():
        baseline.update(module.before)
    return Ticket(ticket.request, baseline, {**baseline, **ticket.reference}, ticket.probe, ticket.mutants)


TICKETS = {name: partial(dispatch, name) for name in SERVICES}
TICKETS["retry"] = retry
TICKETS["exclusions"] = exclusions
TICKETS["clocks"] = clocks
