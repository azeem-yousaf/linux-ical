namespace ICloudCalendar.Web.Models;

/// <summary>Where an event location sits on the map, and how closely the preview should frame it.</summary>
public sealed record MapPoint(double Latitude, double Longitude, int Zoom);
