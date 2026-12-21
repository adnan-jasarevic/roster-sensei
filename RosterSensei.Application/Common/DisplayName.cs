using System.Globalization;
using System.Text;

namespace RosterSensei.Application.Common;

// Display names are what teammates see on rosters, matches and stats. Any characters are allowed, since Steam
// names often have spaces, symbols or non-Latin letters, but no control characters, and whitespace is
// collapsed so two names can't differ only in invisible spacing. Accent marks are kept, but at most a few on one
// letter: "zalgo" text stacks dozens, which draw over the lines above and below.
public static class DisplayName
{
    public const int MinLength = 3;
    public const int MaxLength = 32;

    // Enough for any real language, even typed as separate marks (Vietnamese "ệ" is e + two marks).
    public const int MaxMarksPerLetter = 3;

    // The name a new account starts with when its Steam name can't be used.
    public const string Fallback = "Player";

    // What a deleted account shows as. Nobody else can take it, so stats never look like they're from one.
    public const string Deleted = "Deleted player";

    public static bool IsReserved(string? value) =>
        string.Equals(Clean(value), Deleted, StringComparison.OrdinalIgnoreCase);

    // Trims, removes control and format characters, collapses whitespace and drops marks stacked past
    // MaxMarksPerLetter. Doesn't shorten otherwise.
    public static string Clean(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        var builder = new StringBuilder(value.Length);
        var lastWasSpace = false;
        var marks = 0;
        foreach (var rune in value.EnumerateRunes())
        {
            var category = Rune.GetUnicodeCategory(rune);
            if (Rune.IsWhiteSpace(rune))
            {
                if (!lastWasSpace && builder.Length > 0)
                    builder.Append(' ');
                lastWasSpace = true;
                marks = 0;
                continue;
            }
            if (category is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.Surrogate
                or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned)
                continue;
            if (IsStackingMark(category) && ++marks > MaxMarksPerLetter)
                continue;
            if (!IsStackingMark(category))
                marks = 0;

            builder.Append(rune.ToString());
            lastWasSpace = false;
        }
        return builder.ToString().TrimEnd();
    }

    // For text shown as it is, such as a Steam name: only drops marks stacked past MaxMarksPerLetter.
    public static string LimitStackedMarks(string value)
    {
        if (!HasStackedMarks(value))
            return value;

        var builder = new StringBuilder(value.Length);
        var marks = 0;
        foreach (var rune in value.EnumerateRunes())
        {
            if (IsStackingMark(Rune.GetUnicodeCategory(rune)))
            {
                if (++marks > MaxMarksPerLetter)
                    continue;
            }
            else
            {
                marks = 0;
            }
            builder.Append(rune.ToString());
        }
        return builder.ToString();
    }

    // True when some letter carries more than MaxMarksPerLetter marks.
    public static bool HasStackedMarks(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return false;

        var marks = 0;
        foreach (var rune in value.EnumerateRunes())
        {
            marks = IsStackingMark(Rune.GetUnicodeCategory(rune)) ? marks + 1 : 0;
            if (marks > MaxMarksPerLetter)
                return true;
        }
        return false;
    }

    // Marks drawn on top of or under the letter before them, which is what zalgo text piles up.
    private static bool IsStackingMark(UnicodeCategory category) =>
        category is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark;

    // Length as people count it, so an emoji or an accented letter counts once.
    public static int Length(string value) => new StringInfo(value).LengthInTextElements;

    public static bool IsValid(string? value)
    {
        var cleaned = Clean(value);
        var length = Length(cleaned);
        return cleaned == value && length >= MinLength && length <= MaxLength && !IsReserved(cleaned);
    }

    // A starting name from a Steam name: cleaned and cut to fit, or the fallback when too little is left.
    public static string FromSteamName(string? steamName)
    {
        var cleaned = Cut(Clean(steamName), MaxLength);
        return Length(cleaned) >= MinLength && !IsReserved(cleaned) ? cleaned : Fallback;
    }

    // The name with a number on the end, for when the plain name is taken. Still at most MaxLength long.
    public static string WithSuffix(string name, int number)
    {
        var suffix = " " + number.ToString(CultureInfo.InvariantCulture);
        return Cut(name, MaxLength - suffix.Length).TrimEnd() + suffix;
    }

    private static string Cut(string value, int maxTextElements)
    {
        var info = new StringInfo(value);
        return info.LengthInTextElements <= maxTextElements
            ? value
            : info.SubstringByTextElements(0, maxTextElements).TrimEnd();
    }
}
