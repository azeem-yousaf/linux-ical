using System.Globalization;
using System.Text;
using Ical.Net;
using Ical.Net.CalendarComponents;
using Ical.Net.DataTypes;
using Ical.Net.Serialization;
using ICloudCalendar.Core;
using NodaTime;
using IcalCalendarEvent = Ical.Net.CalendarComponents.CalendarEvent;

namespace ICloudCalendar.Infrastructure.CalDav;

/// <summary>Builds the iCalendar resource uploaded for a newly created event.</summary>
public static class NewCalendarEventPayload
{
    private const string ProductId = "-//Linux iCloud Calendar//EN";

    public static string Build(string uid, NewCalendarEvent value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(uid);
        ArgumentNullException.ThrowIfNull(value);
        return value.Repeat is null ? BuildSingle(uid, value) : BuildRepeating(uid, value, value.Repeat);
    }

    private static string BuildSingle(string uid, NewCalendarEvent value)
    {
        static string Escape(string text) => text.Replace("\\", "\\\\").Replace("\r\n", "\\n").Replace("\n", "\\n").Replace(",", "\\,").Replace(";", "\\;");
        static string Utc(DateTimeOffset date) => date.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
        static string Date(DateTimeOffset date) => date.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var start = value.IsAllDay ? $"DTSTART;VALUE=DATE:{Date(value.StartsAt)}" : $"DTSTART:{Utc(value.StartsAt)}";
        var end = value.IsAllDay ? $"DTEND;VALUE=DATE:{Date(value.EndsAt)}" : $"DTEND:{Utc(value.EndsAt)}";
        var optional = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(value.Location)) optional.Append("LOCATION:").Append(Escape(value.Location.Trim())).Append("\r\n");
        if (!string.IsNullOrWhiteSpace(value.Description)) optional.Append("DESCRIPTION:").Append(Escape(value.Description.Trim())).Append("\r\n");
        return $"BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:{ProductId}\r\nCALSCALE:GREGORIAN\r\nBEGIN:VEVENT\r\n" +
            $"UID:{uid}\r\nDTSTAMP:{Utc(DateTimeOffset.UtcNow)}\r\n{start}\r\n{end}\r\nSUMMARY:{Escape(value.Title.Trim())}\r\n" + optional + "END:VEVENT\r\nEND:VCALENDAR\r\n";
    }

    private static string BuildRepeating(string uid, NewCalendarEvent value, EventRepeat repeat)
    {
        if (repeat.Until is { } lastDay && lastDay < DateOnly.FromDateTime(value.StartsAt.Date))
            throw new ArgumentException("A repeating event cannot stop before it starts.");

        var calendar = new Ical.Net.Calendar { Version = "2.0", ProductId = ProductId };
        var calendarEvent = new IcalCalendarEvent
        {
            Uid = uid,
            DtStamp = CalDateTime.UtcNow,
            Summary = value.Title.Trim(),
            Location = string.IsNullOrWhiteSpace(value.Location) ? null : value.Location.Trim(),
            Description = string.IsNullOrWhiteSpace(value.Description) ? null : value.Description.Trim()
        };
        var rule = new RecurrencePattern(ToFrequency(repeat.Frequency), 1);

        if (value.IsAllDay)
        {
            calendarEvent.DtStart = new CalDateTime(DateOnly.FromDateTime(value.StartsAt.Date));
            calendarEvent.DtEnd = new CalDateTime(DateOnly.FromDateTime(value.EndsAt.Date));
            if (repeat.Until is { } until) rule.Until = new CalDateTime(until);
        }
        else
        {
            // A repeating event keeps its wall-clock time through daylight-saving changes only when it is
            // anchored to a named time zone, so it is written in the user's zone rather than in UTC.
            var zone = string.IsNullOrWhiteSpace(repeat.TimeZoneId) ? null : DateTimeZoneProviders.Tzdb.GetZoneOrNull(repeat.TimeZoneId.Trim());
            if (zone is null)
            {
                calendarEvent.DtStart = new CalDateTime(value.StartsAt.UtcDateTime, CalDateTime.UtcTzId);
                calendarEvent.DtEnd = new CalDateTime(value.EndsAt.UtcDateTime, CalDateTime.UtcTzId);
            }
            else
            {
                var localStart = Instant.FromDateTimeOffset(value.StartsAt).InZone(zone).ToDateTimeUnspecified();
                var localEnd = Instant.FromDateTimeOffset(value.EndsAt).InZone(zone).ToDateTimeUnspecified();
                calendarEvent.DtStart = new CalDateTime(localStart, zone.Id);
                calendarEvent.DtEnd = new CalDateTime(localEnd, zone.Id);
                calendar.AddTimeZone(VTimeZone.FromDateTimeZone(zone.Id, localStart.AddYears(-1), false));
            }

            if (repeat.Until is { } until)
            {
                // The chosen day is the last on which the event may occur, so the rule runs to that day's final second.
                var nextDay = until.AddDays(1);
                var endOfDay = (zone ?? DateTimeZone.Utc).AtStartOfDay(new LocalDate(nextDay.Year, nextDay.Month, nextDay.Day)).ToDateTimeUtc().AddSeconds(-1);
                rule.Until = new CalDateTime(endOfDay, CalDateTime.UtcTzId);
            }
        }

        calendarEvent.RecurrenceRule = rule;
        calendar.Events.Add(calendarEvent);
        return new CalendarSerializer(calendar).SerializeToString()
            ?? throw new FormatException("The repeating event could not be serialized.");
    }

    private static FrequencyType ToFrequency(EventRepeatFrequency frequency) => frequency switch
    {
        EventRepeatFrequency.Daily => FrequencyType.Daily,
        EventRepeatFrequency.Weekly => FrequencyType.Weekly,
        EventRepeatFrequency.Monthly => FrequencyType.Monthly,
        EventRepeatFrequency.Yearly => FrequencyType.Yearly,
        _ => throw new ArgumentOutOfRangeException(nameof(frequency))
    };
}
