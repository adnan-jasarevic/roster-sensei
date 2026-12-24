using System.Diagnostics;
using Ical.Net.CalendarComponents;
using Ical.Net.DataTypes;
using Ical.Net.Evaluation;
using RosterSensei.Application.Interfaces;
using Calendar = Ical.Net.Calendar;

namespace RosterSensei.Infrastructure.Calendars;

// Works out when the events of a calendar happen, earliest first. Ical.Net can do this for a whole calendar,
// but it can't be stopped: a repeat rule that never matches, or whose dates are all taken out again, keeps it
// busy for hours. So Ical.Net only steps through one rule at a time here, and the clock is checked in between.
// One per read: the time limit is for the whole file.
internal sealed class CalendarOccurrences(Func<CalDateTime, DateTime> toUtc, CancellationToken cancellationToken)
{
    public const string TooMuchWorkMessage = "That calendar's repeating events take too long to work out. Check it for events that repeat every second or minute, or that never happen.";

    // The biggest normal calendar takes about a second; the rest is room for a slow server.
    private static readonly TimeSpan MaxTime = TimeSpan.FromSeconds(10);
    // The clock can't be checked while Ical.Net looks for a rule's next date, so that search is limited too.
    // A day of seconds fits. Rules that look at many dates per step get fewer steps.
    private const int MaxStepsWithoutDate = 100_000;
    private const int MaxDatesWithoutMatch = 1_000_000;

    private readonly Stopwatch _clock = Stopwatch.StartNew();

    public void CheckTime()
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_clock.Elapsed > MaxTime)
            throw new CalendarReadException(TooMuchWorkMessage);
    }

    public IEnumerable<Occurrence> Read(Calendar calendar)
    {
        // Changed or moved occurrences, which replace the one their repeating event gives. Of several changes to
        // the same one the highest SEQUENCE counts, or the last in the file when they don't have one.
        var changed = new Dictionary<(string Uid, DateTime Start), CalendarEvent>();
        foreach (var source in calendar.Events)
        {
            if (ChangedKey(source) is { } key && (!changed.TryGetValue(key, out var other) || source.Sequence > other.Sequence || (source.Sequence == 0 && other.Sequence == 0)))
                changed[key] = source;
        }

        var occurrences = InOrder(calendar.Events.Select(source => Periods(source)
            .Where(p => ChangedKey(source) is { } key
                ? ReferenceEquals(changed[key], source)
                : source.Uid == null || !changed.ContainsKey((source.Uid, p.StartTime.Value)))
            .Select(p => new Occurrence(source, p))), o => o.Period);

        // Two occurrences of the same event at the same time count once.
        Occurrence? previous = null;
        foreach (var occurrence in occurrences)
        {
            CheckTime();
            if (previous == null || !occurrence.Equals(previous))
                yield return occurrence;
            previous = occurrence;
        }
    }

    private static (string, DateTime)? ChangedKey(CalendarEvent source) =>
        source.Uid != null && source.RecurrenceIdentifier is { Range: RecurrenceRange.ThisInstance } id
            ? (source.Uid, id.StartTime.Value)
            : null;

    // One event: its rules (or its start, without any) and extra dates, minus the dates taken out.
    private IEnumerable<Period> Periods(CalendarEvent source)
    {
        if (source.Start is not { } start)
            yield break;

        var length = source.EffectiveDuration;
        var extra = source.RecurrenceDates.GetAllDates().Select(d => new Period(d))
            .Concat(source.RecurrenceDates.GetAllPeriods())
            .OrderBy(p => toUtc(p.StartTime));
        var skippedDays = source.ExceptionDates.GetAllDates().Where(d => !d.HasTime).Select(d => d.Date).ToHashSet();
        var skippedTimes = source.ExceptionDates.GetAllDates().Where(d => d.HasTime).Select(d => d.AsUtc).ToHashSet();
#pragma warning disable CS0618 // Several rules and EXRULE are outdated, but older calendars still have them.
        // Loops, because Select would look up every rule by its number, which is slow in Ical.Net's lists.
        var rules = new List<IEnumerable<Period>>();
        foreach (var rule in source.RecurrenceRules)
            rules.Add(Dates(rule, start));
        var skipRules = new List<IEnumerable<Period>>();
        foreach (var rule in source.ExceptionRules)
            skipRules.Add(Dates(rule, start));
#pragma warning restore CS0618
        if (rules.Count == 0)
            rules.Add([new Period(start)]);

        using var skipped = InOrder(skipRules, p => p).GetEnumerator();
        var hasSkipped = skipped.MoveNext();
        foreach (var period in InOrder(rules.Append(extra), p => p))
        {
            CheckTime();
            while (hasSkipped && skipped.Current.StartTime.AsUtc < period.StartTime.AsUtc)
                hasSkipped = skipped.MoveNext();
            if (hasSkipped && skipped.Current.StartTime.AsUtc == period.StartTime.AsUtc)
                continue;
            if (skippedDays.Contains(period.StartTime.Date) || (skippedTimes.Count > 0 && skippedTimes.Contains(period.StartTime.AsUtc)))
                continue;
            yield return new Period(period.StartTime, period.Duration ?? length);
        }
    }

    // The dates of one rule, with the clock checked at every date.
    private IEnumerable<Period> Dates(RecurrenceRule rule, CalDateTime start)
    {
        CheckTime();
        var options = new EvaluationOptions { MaxUnmatchedIncrementsLimit = MaxSteps(rule) };
        foreach (var period in new RecurrencePatternEvaluator(rule).Evaluate(start, null, options))
        {
            CheckTime();
            yield return period;
        }
        CheckTime();
    }

    private static int MaxSteps(RecurrenceRule rule)
    {
        // About how many dates one step looks at. Lists in a rule can be as long as the file.
        double days = rule.Frequency switch
        {
            Ical.Net.FrequencyType.Yearly => 366,
            Ical.Net.FrequencyType.Monthly => 31,
            Ical.Net.FrequencyType.Weekly => 7,
            _ => 1
        };
        var times = Math.Max(1.0, rule.ByHour.Count) * Math.Max(1, rule.ByMinute.Count) * Math.Max(1, rule.BySecond.Count);
        var filters = 1 + rule.ByMonth.Count + rule.ByWeekNo.Count + rule.ByYearDay.Count + rule.ByMonthDay.Count
            + rule.ByDay.Count + rule.BySetPosition.Count;
        var datesPerStep = days * times * filters;
        if (datesPerStep > MaxDatesWithoutMatch)
            throw new CalendarReadException(TooMuchWorkMessage);
        return (int)Math.Min(MaxStepsWithoutDate, MaxDatesWithoutMatch / datesPerStep);
    }

    // Merges lists that are each in order, reading only as far as needed: a rule can go on forever.
    private IEnumerable<T> InOrder<T>(IEnumerable<IEnumerable<T>> lists, Func<T, Period> period)
    {
        var next = new PriorityQueue<IEnumerator<T>, (DateTime Start, int List)>();
        try
        {
            var count = 0;
            foreach (var list in lists)
                Add(list.GetEnumerator(), count++);
            while (next.TryDequeue(out var first, out var place))
            {
                yield return first.Current;
                Add(first, place.List);
            }
        }
        finally
        {
            foreach (var (list, _) in next.UnorderedItems)
                list.Dispose();
        }

        void Add(IEnumerator<T> list, int place)
        {
            if (list.MoveNext())
                next.Enqueue(list, (toUtc(period(list.Current).StartTime), place));
            else
                list.Dispose();
        }
    }
}
