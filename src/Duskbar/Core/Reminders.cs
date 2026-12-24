// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Globalization;
using System.Text.RegularExpressions;

namespace Duskbar.Notch;

/// <summary>A thing to remember. Without a time it is simply on the list.</summary>
public sealed record Reminder(DateTime? When, bool Daily, string Text)
{
    private const string Form = "yyyy-MM-ddTHH:mm:ss";
    public string Write() => $"{When?.ToString(Form, CultureInfo.InvariantCulture)}|{(Daily ? "d" : "")}|{Text}";

    public static Reminder? Read(string line)
    {
        var p = line.Split(['|'], 3);
        if (p.Length < 3 || p[2].Trim().Length == 0) return null;
        return new(DateTime.TryParseExact(p[0], Form, CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : null, p[1] == "d", p[2]);
    }

    /// <summary>Understands “tea in 10 min”, “call Sam 17:30”, “stretch every day 9:00” and “bins tomorrow 7pm”.</summary>
    public static Reminder Understand(string text, DateTime now)
    {
        var left = " " + text.Trim() + " ";
        bool Take(string pattern, out Match m) { m = Regex.Match(left, pattern, RegexOptions.IgnoreCase); if (m.Success) left = left.Remove(m.Index, m.Length).Insert(m.Index, " "); return m.Success; }
        DateTime? when = null;
        var daily = Take(@"\s(every day|daily)(?=\s)", out _);
        var tomorrow = Take(@"\stomorrow(?=\s)", out _);
        if (Take(@"\sin (\d{1,4}) ?(m|min|mins|minutes?|h|hr|hrs|hours?)(?=\s)", out var span)) when = now.AddMinutes(int.Parse(span.Groups[1].Value) * (span.Groups[2].Value.ToLowerInvariant()[0] == 'h' ? 60 : 1));
        else if (Take(@"\s(?:at )?([01]?\d|2[0-3]):([0-5]\d) ?(am|pm)?(?=\s)", out var t) || Take(@"\s(?:at )?(1[0-2]|[1-9])() ?(am|pm)(?=\s)", out t))
        {
            var hour = int.Parse(t.Groups[1].Value); var half = t.Groups[3].Value.ToLowerInvariant();
            if (half == "pm" && hour < 12) hour += 12; else if (half == "am" && hour == 12) hour = 0;
            when = now.Date.AddHours(hour).AddMinutes(t.Groups[2].Value.Length > 0 ? int.Parse(t.Groups[2].Value) : 0);
            if (tomorrow || when <= now) when = when.Value.AddDays(1);
        }
        else if (daily || tomorrow) when = now.Date.AddDays(1).AddHours(9);
        var words = Regex.Replace(left, @"\s+", " ").Trim().Replace('|', '/');
        return new(when, daily && when is not null, words.Length > 0 ? words : "Reminder");
    }

    /// <summary>What is left after pressing Done: a daily one comes back at its next time.</summary>
    public Reminder? Next(DateTime now)
    {
        if (!Daily || When is not { } t) return null;
        while (t <= now) t = t.AddDays(1);
        return this with { When = t };
    }
}

/// <summary>Works out a sum typed into Start, such as 12*(3+4) or 15% of nothing at all.</summary>
internal static class Sum
{
    public static double? Of(string text)
    {
        var s = text.Replace(" ", "").Replace('×', '*').Replace('÷', '/').Replace(',', '.').TrimEnd('=');
        if (s.Length is < 3 or > 100 || !Regex.IsMatch(s, @"^[\d.+\-*/^()%]+$") || !Regex.IsMatch(s, @"[\d)%][+\-*/^%]") || Regex.IsMatch(s, @"^\d+(-\d+){2,}$")) return null;
        var i = 0;
        var v = Add();
        return i == s.Length && !double.IsNaN(v) && !double.IsInfinity(v) ? v : null;
        double Add() { var a = Times(); while (i < s.Length && s[i] is '+' or '-') a = s[i++] == '+' ? a + Times() : a - Times(); return a; }
        double Times() { var a = Sign(); while (i < s.Length && s[i] is '*' or '/') a = s[i++] == '*' ? a * Sign() : a / Sign(); return a; }
        double Sign() { if (i < s.Length && s[i] == '-') { i++; return -Sign(); } return Power(); }
        double Power() { var a = Part(); if (i < s.Length && s[i] == '^') { i++; return Math.Pow(a, Sign()); } return a; }
        double Part()
        {
            double a;
            if (i < s.Length && s[i] == '(') { i++; a = Add(); if (i >= s.Length || s[i++] != ')') return double.NaN; }
            else { var from = i; while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.')) i++; if (!double.TryParse(s.Substring(from, i - from), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out a)) return double.NaN; }
            while (i < s.Length && s[i] == '%') { i++; a /= 100; }
            return a;
        }
    }
}
