using Ical.Net;
using ICloudCalendar.Infrastructure.CalDav;
using Shouldly;
using Xunit;

namespace ICloudCalendar.Core.Tests;

public sealed class ImportedCalendarPayloadTests
{
    [Fact]
    public void SplitCreatesOneCalDavResourcePerEventUid()
    {
        const string payload = """
            BEGIN:VCALENDAR
            VERSION:2.0
            BEGIN:VEVENT
            UID:first@example.com
            DTSTART:20260824T090000Z
            DTEND:20260824T100000Z
            SUMMARY:First
            END:VEVENT
            BEGIN:VEVENT
            UID:second@example.com
            DTSTART:20260825T090000Z
            DTEND:20260825T100000Z
            SUMMARY:Second
            END:VEVENT
            END:VCALENDAR
            """;

        var resources = ImportedCalendarPayload.Split(payload);

        resources.Count.ShouldBe(2);
        resources.Select(item => Calendar.Load(item)!.Events.Single().Uid)
            .ShouldBe(["first@example.com", "second@example.com"], ignoreOrder: true);
    }

    [Fact]
    public void SplitKeepsRecurringMasterAndExceptionTogether()
    {
        const string payload = """
            BEGIN:VCALENDAR
            VERSION:2.0
            BEGIN:VEVENT
            UID:series@example.com
            DTSTART:20260824T090000Z
            DTEND:20260824T100000Z
            RRULE:FREQ=DAILY;COUNT=3
            SUMMARY:Daily stand-up
            END:VEVENT
            BEGIN:VEVENT
            UID:series@example.com
            RECURRENCE-ID:20260825T090000Z
            DTSTART:20260825T110000Z
            DTEND:20260825T120000Z
            SUMMARY:Moved stand-up
            END:VEVENT
            END:VCALENDAR
            """;

        var resources = ImportedCalendarPayload.Split(payload);

        resources.Count.ShouldBe(1);
        var events = Calendar.Load(resources[0])!.Events;
        events.Count.ShouldBe(2);
        events.ShouldContain(item => item.RecurrenceIdentifier == null);
        events.ShouldContain(item => item.RecurrenceIdentifier != null);
    }

    [Fact]
    public void SplitRejectsFilesWithoutEvents()
    {
        const string payload = "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nEND:VCALENDAR\r\n";

        Should.Throw<FormatException>(() => ImportedCalendarPayload.Split(payload))
            .Message.ShouldBe("The selected file does not contain any events.");
    }
}
