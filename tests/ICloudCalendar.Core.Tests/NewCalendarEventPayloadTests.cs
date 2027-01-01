using Ical.Net;
using ICloudCalendar.Core;
using ICloudCalendar.Infrastructure.CalDav;
using Shouldly;
using Xunit;

namespace ICloudCalendar.Core.Tests;

public sealed class NewCalendarEventPayloadTests
{
    [Fact]
    public void BuildsASingleEventWithoutARecurrenceRule()
    {
        var payload = NewCalendarEventPayload.Build("single@example.com", Timed(repeat: null));

        payload.ShouldNotContain("RRULE");
        Calendar.Load(payload)!.Events.Single().Summary.ShouldBe("Standup");
    }

    [Theory]
    [InlineData(EventRepeatFrequency.Daily, "FREQ=DAILY")]
    [InlineData(EventRepeatFrequency.Weekly, "FREQ=WEEKLY")]
    [InlineData(EventRepeatFrequency.Monthly, "FREQ=MONTHLY")]
    [InlineData(EventRepeatFrequency.Yearly, "FREQ=YEARLY")]
    public void BuildsARuleForEachRepeatFrequency(EventRepeatFrequency frequency, string expected)
    {
        var payload = NewCalendarEventPayload.Build("repeat@example.com", Timed(new EventRepeat(frequency, null, "Europe/London")));

        payload.ShouldContain(expected);
        payload.ShouldNotContain("UNTIL");
        payload.ShouldNotContain("COUNT");
    }

    [Fact]
    public void RepeatingEventsKeepTheirLocalTimeAcrossDaylightSavingChanges()
    {
        // 09:00 in London on Monday 1 March 2027 (GMT); British Summer Time begins on 28 March.
        var payload = NewCalendarEventPayload.Build(
            "weekly@example.com",
            Timed(new EventRepeat(EventRepeatFrequency.Weekly, new DateOnly(2027, 4, 5), "Europe/London")));

        payload.ShouldContain("BEGIN:VTIMEZONE");
        payload.ShouldContain("DTSTART;TZID=Europe/London:20270301T090000");
        var starts = new IcalNetCalendarPayloadParser(new FixedProjectionWindow())
            .Parse("work", "weekly.ics", "etag", payload)
            .Select(item => item.StartsAt)
            .Order()
            .ToArray();

        starts.Length.ShouldBe(6);
        starts[0].ShouldBe(new DateTimeOffset(2027, 3, 1, 9, 0, 0, TimeSpan.Zero));
        starts[3].ShouldBe(new DateTimeOffset(2027, 3, 22, 9, 0, 0, TimeSpan.Zero));
        starts[4].ShouldBe(new DateTimeOffset(2027, 3, 29, 8, 0, 0, TimeSpan.Zero));
        starts[5].ShouldBe(new DateTimeOffset(2027, 4, 5, 8, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public void AllDayRepeatsIncludeTheDayTheyStopOn()
    {
        var day = new DateTimeOffset(2027, 3, 1, 0, 0, 0, TimeSpan.Zero);
        var payload = NewCalendarEventPayload.Build(
            "daily@example.com",
            new NewCalendarEvent("work", "Holiday", day, day.AddDays(1), true, Repeat: new EventRepeat(EventRepeatFrequency.Daily, new DateOnly(2027, 3, 3))));

        payload.ShouldContain("DTSTART;VALUE=DATE:20270301");
        new IcalNetCalendarPayloadParser(new FixedProjectionWindow())
            .Parse("work", "daily.ics", "etag", payload)
            .Count.ShouldBe(3);
    }

    [Fact]
    public void UnknownTimeZonesFallBackToUtc()
    {
        var payload = NewCalendarEventPayload.Build(
            "utc@example.com",
            Timed(new EventRepeat(EventRepeatFrequency.Monthly, null, "Not/AZone")));

        payload.ShouldContain("DTSTART:20270301T090000Z");
        payload.ShouldNotContain("VTIMEZONE");
    }

    [Fact]
    public void RejectsARepeatThatStopsBeforeTheEventStarts()
    {
        Should.Throw<ArgumentException>(() => NewCalendarEventPayload.Build(
            "invalid@example.com",
            Timed(new EventRepeat(EventRepeatFrequency.Daily, new DateOnly(2027, 2, 1), "Europe/London"))));
    }

    private static NewCalendarEvent Timed(EventRepeat? repeat)
    {
        var start = new DateTimeOffset(2027, 3, 1, 9, 0, 0, TimeSpan.Zero);
        return new NewCalendarEvent("work", "Standup", start, start.AddMinutes(30), false, "Studio", "Notes; with, punctuation", repeat);
    }

    private sealed class FixedProjectionWindow : ICalendarProjectionWindow
    {
        public DateTimeOffset StartsAt => new(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);
        public DateTimeOffset EndsAt => new(2028, 1, 1, 0, 0, 0, TimeSpan.Zero);
    }
}
