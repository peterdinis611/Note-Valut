using NoteValut.Domain.Entities;
using NoteValut.Domain.Enums;

namespace NoteValut.Domain.Rules;

public static class RecurrenceRules
{
    public static bool OccursOn(Habit habit, DateOnly date)
    {
        if (!habit.IsActive)
        {
            return false;
        }

        return habit.Recurrence switch
        {
            RecurrenceKind.Daily => true,
            RecurrenceKind.Weekly => habit.Weekday is { } day && date.DayOfWeek == day,
            _ => false
        };
    }

    public static DateOnly? NextOccurrence(Habit habit, DateOnly fromInclusive)
    {
        if (!habit.IsActive)
        {
            return null;
        }

        if (habit.Recurrence == RecurrenceKind.Daily)
        {
            return fromInclusive;
        }

        if (habit.Recurrence == RecurrenceKind.Weekly && habit.Weekday is { } weekday)
        {
            var delta = ((int)weekday - (int)fromInclusive.DayOfWeek + 7) % 7;
            return fromInclusive.AddDays(delta);
        }

        return null;
    }

    public static IReadOnlyList<DateOnly> OccurrencesInRange(Habit habit, DateOnly from, DateOnly to)
    {
        if (to < from)
        {
            return [];
        }

        var dates = new List<DateOnly>();
        for (var day = from; day <= to; day = day.AddDays(1))
        {
            if (OccursOn(habit, day))
            {
                dates.Add(day);
            }
        }

        return dates;
    }
}
