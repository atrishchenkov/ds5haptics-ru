using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

internal static class IniHelper
{
    static readonly Regex SectionRegex = new Regex(@"(?ims)^[ \t]*\[([^\r\n\]]+)\][^\r\n]*(?:\r?\n|$)(.*?)(?=^[ \t]*\[|\z)", RegexOptions.Compiled);

    public static string GetGeneralValue(string text, string key, string fallback)
    {
        string result = fallback;
        foreach (Match sec in SectionRegex.Matches(text))
        {
            if (!sec.Groups[1].Value.Trim().Equals("general", StringComparison.OrdinalIgnoreCase)) continue;
            var matches = Regex.Matches(sec.Groups[2].Value, @"(?im)^[ \t]*" + Regex.Escape(key) + @"[ \t]*=[ \t]*([^\r\n#;]*)");
            if (matches.Count > 0) result = matches[matches.Count - 1].Groups[1].Value.Trim();
        }
        return result;
    }

    public static string SetGeneralValues(string text, Dictionary<string, string> updates)
    {
        var matches = SectionRegex.Matches(text);
        var generalMatches = new List<Match>();
        foreach (Match m in matches)
            if (m.Groups[1].Value.Trim().Equals("general", StringComparison.OrdinalIgnoreCase)) generalMatches.Add(m);
        if (generalMatches.Count == 0) throw new InvalidDataException("В файле нет раздела [general].");

        string newline = text.Contains("\r\n") ? "\r\n" : "\n";
        string result = text;

        foreach (var kv in updates)
        {
            var curGenerals = new List<Match>();
            foreach (Match m in SectionRegex.Matches(result))
                if (m.Groups[1].Value.Trim().Equals("general", StringComparison.OrdinalIgnoreCase)) curGenerals.Add(m);

            Match targetSec = null;
            Match targetLine = null;
            for (int i = curGenerals.Count - 1; i >= 0; i--)
            {
                var km = Regex.Matches(curGenerals[i].Groups[2].Value, @"(?im)^([ \t]*" + Regex.Escape(kv.Key) + @"[ \t]*=[ \t]*)([^\r\n]*)");
                if (km.Count > 0)
                {
                    targetSec = curGenerals[i];
                    targetLine = km[km.Count - 1];
                    break;
                }
            }

            if (targetSec != null && targetLine != null)
            {
                Group bodyGrp = targetSec.Groups[2];
                string body = bodyGrp.Value;
                var comment = Regex.Match(targetLine.Groups[2].Value, @"(\s+[#;].*)$");
                string line = targetLine.Groups[1].Value + kv.Value + (comment.Success ? comment.Value : "");
                body = body.Remove(targetLine.Index, targetLine.Length).Insert(targetLine.Index, line);
                result = result.Substring(0, bodyGrp.Index) + body + result.Substring(bodyGrp.Index + bodyGrp.Length);
            }
            else
            {
                Match sec = curGenerals[curGenerals.Count - 1];
                Group bodyGrp = sec.Groups[2];
                string body = bodyGrp.Value;
                if (body.Length > 0 && !body.EndsWith("\n")) body += newline;
                body += kv.Key + " = " + kv.Value + newline;
                result = result.Substring(0, bodyGrp.Index) + body + result.Substring(bodyGrp.Index + bodyGrp.Length);
            }
        }
        return result;
    }

    public static List<string> ListGameSections(string text)
    {
        var list = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match sec in SectionRegex.Matches(text))
        {
            string name = sec.Groups[1].Value.Trim();
            if (name.Equals("general", StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(name)) continue;
            if (seen.Add(name)) list.Add(name);
        }
        return list;
    }

    public static string GetSectionValue(string text, string section, string key, string fallback)
    {
        string result = fallback;
        foreach (Match sec in SectionRegex.Matches(text))
        {
            if (!sec.Groups[1].Value.Trim().Equals(section, StringComparison.OrdinalIgnoreCase)) continue;
            var matches = Regex.Matches(sec.Groups[2].Value, @"(?im)^[ \t]*" + Regex.Escape(key) + @"[ \t]*=[ \t]*([^\r\n#;]*)");
            if (matches.Count > 0) result = matches[matches.Count - 1].Groups[1].Value.Trim();
        }
        return result;
    }

    public static string UpsertSection(string text, string section, Dictionary<string, string> values)
    {
        string newline = text.Contains("\r\n") ? "\r\n" : "\n";
        string result = text;
        Match found = null;
        foreach (Match sec in SectionRegex.Matches(result))
            if (sec.Groups[1].Value.Trim().Equals(section, StringComparison.OrdinalIgnoreCase)) found = sec;

        if (found == null)
        {
            if (result.Length > 0 && !result.EndsWith("\n")) result += newline;
            result += newline + "[" + section + "]" + newline;
            foreach (var kv in values)
                if (kv.Value != null) result += kv.Key + " = " + kv.Value + newline;
            return result;
        }

        Group bodyGrp = found.Groups[2];
        string body = bodyGrp.Value;
        foreach (var kv in values)
        {
            var km = Regex.Matches(body, @"(?im)^([ \t]*" + Regex.Escape(kv.Key) + @"[ \t]*=[ \t]*)([^\r\n]*)(\r?\n|$)");
            if (kv.Value == null)
            {
                for (int i = km.Count - 1; i >= 0; i--)
                    body = body.Remove(km[i].Index, km[i].Length);
            }
            else if (km.Count > 0)
            {
                Match m = km[km.Count - 1];
                var comment = Regex.Match(m.Groups[2].Value, @"(\s+[#;].*)$");
                string line = m.Groups[1].Value + kv.Value + (comment.Success ? comment.Value : "") + m.Groups[3].Value;
                body = body.Remove(m.Index, m.Length).Insert(m.Index, line);
            }
            else
            {
                if (body.Length > 0 && !body.EndsWith("\n")) body += newline;
                body += kv.Key + " = " + kv.Value + newline;
            }
        }
        return result.Substring(0, bodyGrp.Index) + body + result.Substring(bodyGrp.Index + bodyGrp.Length);
    }

    public static string DeleteSection(string text, string section)
    {
        string result = text;
        var matches = SectionRegex.Matches(result);
        for (int i = matches.Count - 1; i >= 0; i--)
        {
            if (matches[i].Groups[1].Value.Trim().Equals(section, StringComparison.OrdinalIgnoreCase))
                result = result.Remove(matches[i].Index, matches[i].Length);
        }
        return result;
    }

    public static void WriteAtomic(string path, string content, bool utf8Bom)
    {
        string tmp = path + ".tmp";
        var enc = new UTF8Encoding(utf8Bom);
        File.WriteAllText(tmp, content, enc);
        for (int attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                if (File.Exists(path)) File.Replace(tmp, path, null);
                else File.Move(tmp, path);
                return;
            }
            catch (IOException)
            {
                if (attempt == 4)
                {
                    File.Copy(tmp, path, true);
                    try { File.Delete(tmp); } catch { }
                    return;
                }
                Thread.Sleep(60);
            }
        }
    }
}
