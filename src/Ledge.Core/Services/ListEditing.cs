namespace Ledge.Core.Services;

using System.Globalization;
using System.Text.RegularExpressions;

public static class ListEditing
{
    private static readonly Regex Marker = new(@"^([ \t]*)([-*•]|[0-9]{1,9}[.)]) +", RegexOptions.CultureInvariant);

    public static (int Start, int Length, string Text, int Caret)? Edit(string text, int caret, string key, bool shift = false)
    {
        if (caret < 0 || caret > text.Length || key is not ("Return" or "Enter" or "Tab" or "Back")) return null;
        var start = caret == 0 ? 0 : text.LastIndexOf('\n', caret - 1) + 1;
        var end = text.IndexOf('\n', caret);
        if (end < 0) end = text.Length;
        var line = text[start..end].TrimEnd('\r');
        var match = Marker.Match(line);
        if (!match.Success || caret < start + match.Length) return null;
        var indent = match.Groups[1].Value;
        var marker = match.Groups[2].Value;
        var empty = string.IsNullOrWhiteSpace(line[match.Length..]);
        if ((key is "Enter" or "Return") && !shift)
        {
            if (empty) return (start, line.Length, "", start);
            if (char.IsAsciiDigit(marker[0]))
                marker = (int.Parse(marker[..^1], CultureInfo.InvariantCulture) + 1).ToString(CultureInfo.InvariantCulture) + marker[^1];
            var newline = text.Contains("\r\n") ? "\r\n" : "\n";
            var insert = newline + indent + marker + " ";
            return (caret, 0, insert, caret + insert.Length);
        }
        if (key == "Back" && empty) return (start, line.Length, "", start);
        if (key == "Tab")
        {
            if (!shift) return (start, 0, "    ", caret + 4);
            var remove = indent.StartsWith('\t') ? 1 : Math.Min(4, indent.TakeWhile(c => c == ' ').Count());
            return (start, remove, "", caret - remove);
        }
        return null;
    }
}
