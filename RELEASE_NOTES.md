# Linux iCloud Calendar v1.4.0

## What changed since v1.3.3

- Added a **map preview** for events whose location is a postal address, shown in the day view and the event editor; select it to open the place in OpenStreetMap.
- Added **repeating events**: new events can repeat daily, weekly, monthly, or yearly, with an optional date to stop on, and keep their local time across daylight-saving changes.
- Address lookups and map tiles are fetched by the local service rather than the browser, and locations that are not addresses, such as "Studio", are never looked up.
- Biased address suggestions toward your own country so that common street names are not crowded out by matches elsewhere.
- Fixed the event editor hiding the notes field and the save buttons on tall windows.
- Fixed the calendar heading widening the page on narrow screens in weeks that span two months.
- Added unit and browser regression coverage for map previews, repeat rules, time zones, and the editor layout.

## Updating

Use **Update now** in the application’s update banner. You can still download the package manually, extract it, and run `./install.sh`. Your existing account configuration and local calendar database are preserved.

Packages are provided for Linux x64 and ARM64. Verify downloads with the included `SHA256SUMS` file.
