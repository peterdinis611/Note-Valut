using NoteValut.Domain.Entities;
using NoteValut.Domain.Enums;
using NoteValut.Domain.Rules;

namespace NoteValut.Domain.Tests;

public class RecurrenceRulesTests
{
    [Fact]
    public void Daily_habit_occurs_every_day()
    {
        var habit = new Habit { Title = "Walk", Recurrence = RecurrenceKind.Daily, IsActive = true };
        Assert.True(RecurrenceRules.OccursOn(habit, new DateOnly(2026, 12, 19)));
        Assert.Equal(new DateOnly(2026, 12, 19), RecurrenceRules.NextOccurrence(habit, new DateOnly(2026, 12, 19)));
    }

    [Fact]
    public void Weekly_habit_occurs_only_on_weekday()
    {
        var habit = new Habit
        {
            Title = "Review",
            Recurrence = RecurrenceKind.Weekly,
            Weekday = DayOfWeek.Friday,
            IsActive = true
        };

        Assert.False(RecurrenceRules.OccursOn(habit, new DateOnly(2026, 12, 19))); // Saturday
        Assert.True(RecurrenceRules.OccursOn(habit, new DateOnly(2026, 12, 18)));
        Assert.Equal(new DateOnly(2026, 12, 25), RecurrenceRules.NextOccurrence(habit, new DateOnly(2026, 12, 19)));
    }

    [Fact]
    public void Inactive_habit_never_occurs()
    {
        var habit = new Habit { Recurrence = RecurrenceKind.Daily, IsActive = false };
        Assert.False(RecurrenceRules.OccursOn(habit, DateOnly.FromDateTime(DateTime.Today)));
        Assert.Null(RecurrenceRules.NextOccurrence(habit, DateOnly.FromDateTime(DateTime.Today)));
    }

    [Fact]
    public void Range_lists_matching_days()
    {
        var habit = new Habit { Recurrence = RecurrenceKind.Weekly, Weekday = DayOfWeek.Monday, IsActive = true };
        var days = RecurrenceRules.OccurrencesInRange(habit, new DateOnly(2026, 12, 14), new DateOnly(2026, 12, 27));
        Assert.Equal([new DateOnly(2026, 12, 14), new DateOnly(2026, 12, 21)], days);
    }

    [Fact]
    public void Weekly_habit_without_weekday_never_occurs()
    {
        var habit = new Habit { Recurrence = RecurrenceKind.Weekly, IsActive = true };
        Assert.False(RecurrenceRules.OccursOn(habit, new DateOnly(2026, 12, 21)));
        Assert.Null(RecurrenceRules.NextOccurrence(habit, new DateOnly(2026, 12, 21)));
    }

    [Fact]
    public void Backwards_range_is_empty()
    {
        var habit = new Habit { Recurrence = RecurrenceKind.Daily, IsActive = true };
        Assert.Empty(RecurrenceRules.OccurrencesInRange(habit, new DateOnly(2026, 12, 22), new DateOnly(2026, 12, 21)));
    }
}
