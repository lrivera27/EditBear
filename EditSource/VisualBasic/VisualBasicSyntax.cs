using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.EditSource;

internal static class VisualBasicSyntax
{
    internal const string Identifier = @"(?:[A-Z_]\w*|\[[A-Z_]\w*\])";
    private const string Header = @"^(?:(?:PUBLIC|PRIVATE|FRIEND|PROTECTED|SHARED|READONLY|OVERRIDES|OVERLOADS|OVERRIDABLE|NOTINHERITABLE|ASYNC)\s+)*" +
        @"(?:(CLASS|MODULE|SUB|FUNCTION|PROPERTY|DIM|CONST)\s+)?(" + Identifier + @")(.*)$";

    // VB reserved words are valid declaration names only inside brackets
    private const string Reserved =
        " AddressOf AddHandler Alias And AndAlso As Boolean ByRef Byte ByVal Call Case Catch CBool CByte CChar CDate " +
        "CDec CDbl Char CInt Class CLng CObj Const Continue CSByte CShort CSng CStr CType CUInt CULng CUShort Date " +
        "Decimal Declare Default Delegate Dim DirectCast Do Double Each Else ElseIf End Enum Erase Error Event Exit False " +
        "Finally For Friend Function Get GetType GetXmlNamespace Global GoTo Handles If Implements Imports In Inherits " +
        "Integer Interface Is IsNot Let Lib Like Long Loop Me Mod Module MustInherit MustOverride MyBase MyClass NameOf " +
        "Namespace Narrowing Next New Not Nothing NotInheritable NotOverridable Object Of On Operator Option Optional Or " +
        "OrElse Overloads Overridable Overrides ParamArray Partial Private Property Protected Public RaiseEvent ReadOnly " +
        "ReDim REM RemoveHandler Resume Return SByte Select Set Shadows Shared Short Single Static Step Stop String Structure " +
        "Sub SyncLock Then Throw To True Try TryCast TypeOf UInteger ULong UShort Using When While Widening With WithEvents " +
        "WriteOnly Xor EndIf Gosub Variant Wend ";

    internal static bool IsReserved(string name)
    {
        return Reserved.Contains($" {name} ", StringComparison.OrdinalIgnoreCase);
    }

    // Generation and cross-language reference checks require a simple, self-contained type
    internal static List<VisualBasicMember>? ReadMembers(string source, HashSet<string>? usedNames = null)
    {
        var members = new List<VisualBasicMember>();
        VisualBasicMember? method = null;
        var closed = false;
        foreach (var line in SourceText.From(source).Lines)
        {
            var text = line.ToString();
            var code = Regex.Replace(text, @"""[^""]*""|'.*", " ").Trim().ToUpperInvariant();
            if (code.Length == 0 || code.StartsWith("REM ") || code == "REM")
            {
                continue;
            }

            if (code.EndsWith('_') || text.Contains('＂')
                || Regex.IsMatch(code, @"[^\x00-\x7F]|[""#:$]|<[A-Z_!/?%]|\b(?:PARTIAL|DELEGATE)\b"))
            {
                return null;
            }

            // Imported or inherited members can be used without a local declaration
            if (usedNames != null && (method != null || code.Contains('=')))
            {
                var identifiers = Regex.Matches(code, @"[A-Z_]\w*").Select(match => match.Value);
                usedNames.UnionWith(identifiers);
            }

            if (method is not null)
            {
                if (code == "END " + method.Kind)
                {
                    method.End = line;
                    method = null;
                }
                else if (!code.EndsWith("EXIT " + method.Kind, StringComparison.Ordinal)
                    && Regex.IsMatch(code, @"\b(SUB|FUNCTION|MODULE|CLASS)\b"))
                {
                    return null;
                }

                continue;
            }

            if (Regex.IsMatch(code, @"^(OPTION |IMPORTS |NAMESPACE |END NAMESPACE$|IMPLEMENTS |INHERITS )"))
            {
                continue;
            }

            if (members.Count > 0 && !closed && code == "END " + members[0].Kind)
            {
                members[0].End = line;
                closed = true;
                continue;
            }

            if (closed)
            {
                return null;
            }

            var member = ReadHeader(code, line, members.Count == 0);
            if (member == null)
            {
                return null;
            }

            members.Add(member);
            if (member.IsMethod)
            {
                method = member;
            }
        }

        return closed ? members : null;
    }

    private static VisualBasicMember? ReadHeader(string code, TextLine line, bool expectContainer)
    {
        var header = Regex.Match(code, Header);
        if (!header.Success)
        {
            return null;
        }

        var kind = header.Groups[1].Value;
        var name = header.Groups[2].Value;
        var rest = header.Groups[3].Value.Trim();
        var container = kind is "CLASS" or "MODULE";
        var constructor = kind == "SUB" && name == "NEW";
        if (container != expectContainer || !constructor && (IsReserved(name) || name == "_")
            || container && rest.Length > 0
            || kind is "SUB" or "FUNCTION" && !CompleteSignature(rest)
            || !container && kind is not ("SUB" or "FUNCTION") && (!rest.StartsWith("AS ") || rest.Contains(',')))
        {
            return null;
        }

        return new VisualBasicMember
        {
            Kind = kind,
            Name = name.Trim('[', ']'),
            Start = line,
            End = line,
        };
    }

    private static bool CompleteSignature(string rest)
    {
        return rest.StartsWith('(')
            && rest.Count(c => c == '(') == rest.Count(c => c == ')')
            && !Regex.IsMatch(rest, @"(?:,|\.|\s(?:AS|IMPLEMENTS|HANDLES))$");
    }
}
