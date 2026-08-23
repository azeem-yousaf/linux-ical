# Linux iCloud Calendar v1.3.3

## What changed since v1.3.2

- Added an **Import .ics** action that lets you choose the destination iCloud calendar before uploading a file.
- Added support for importing every event in an iCalendar file, including recurring series, recurrence exceptions, time zones, alarms, locations, and notes.
- Added validation and clear error handling for empty, malformed, oversized, unavailable-calendar, credential, authentication, and connection cases.
- Automatically synchronizes the selected calendar after an import so newly added events appear locally and across connected devices.
- Added parser and browser regression coverage for multi-event files, recurring events, calendar selection, and multipart uploads.

## Updating

Use **Update now** in the application’s update banner. You can still download the package manually, extract it, and run `./install.sh`. Your existing account configuration and local calendar database are preserved.

Packages are provided for Linux x64 and ARM64. Verify downloads with the included `SHA256SUMS` file.
