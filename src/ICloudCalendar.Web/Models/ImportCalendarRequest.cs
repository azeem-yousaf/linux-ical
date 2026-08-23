namespace ICloudCalendar.Web.Models;

public sealed class ImportCalendarRequest
{
    public string CalendarId { get; init; } = string.Empty;
    public IFormFile? File { get; init; }
}
