using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Microsoft.Playwright;
using Shouldly;
using Xunit;

namespace ICloudCalendar.Core.Tests;

public sealed class CalendarBrowserTests : IAsyncLifetime
{
    private readonly string _databasePath = Path.Combine(
        Path.GetTempPath(),
        $"icloud-calendar-browser-{Guid.NewGuid():N}.db");
    private readonly List<string> _browserErrors = [];
    private Process? _server;
    private IPlaywright? _playwright;
    private IBrowser? _browser;
    private Uri? _applicationUri;

    [Fact]
    public async Task UpdateBannerOffersReleaseDetailsAndInstallsInPlace()
    {
        var page = await _browser!.NewPageAsync(new BrowserNewPageOptions
        {
            ViewportSize = new ViewportSize { Width = 1000, Height = 760 }
        });
        await MockLocalApiAsync(page, offerUpdate: true);
        await page.GotoAsync(_applicationUri!.AbsoluteUri, new PageGotoOptions { WaitUntil = WaitUntilState.NetworkIdle });

        await Assertions.Expect(page.Locator("#update-banner")).ToBeVisibleAsync();
        await Assertions.Expect(page.GetByRole(AriaRole.Link, new() { Name = "View release" })).ToHaveAttributeAsync("href", "https://github.com/azeem-yousaf/linux-ical/releases/tag/v1.2.0");
        await page.GetByRole(AriaRole.Button, new() { Name = "Update now" }).ClickAsync();
        await Assertions.Expect(page.Locator("#update-copy")).ToContainTextAsync("Installing now");
        await Assertions.Expect(page.Locator("#app-version")).ToHaveTextAsync("v1.2.0", new() { Timeout = 5000 });
        await Assertions.Expect(page.Locator("#update-banner")).ToBeHiddenAsync();
    }

    [Fact]
    public async Task CalendarUiRendersAgendaAndProtectsCredentials()
    {
        var page = await _browser!.NewPageAsync(new BrowserNewPageOptions
        {
            ViewportSize = new ViewportSize { Width = 1440, Height = 1000 }
        });
        page.Console += (_, message) =>
        {
            if (StringComparer.Ordinal.Equals(message.Type, "error"))
            {
                _browserErrors.Add(message.Text);
            }
        };
        page.PageError += (_, error) => _browserErrors.Add(error);
        await MockLocalApiAsync(page);

        var response = await page.GotoAsync(
            _applicationUri!.AbsoluteUri,
            new PageGotoOptions { WaitUntil = WaitUntilState.NetworkIdle });

        response.ShouldNotBeNull();
        response.Status.ShouldBe((int)HttpStatusCode.OK);
        await Assertions.Expect(page.GetByText("AT A GLANCE", new() { Exact = true })).ToHaveCountAsync(0);
        await Assertions.Expect(page.Locator("#app-version")).ToBeVisibleAsync();
        await Assertions.Expect(page.Locator("#sync-state")).ToHaveTextAsync("Up to date");
        await Assertions.Expect(page.Locator("#sync-detail")).ToContainTextAsync("Synced 2 minutes ago");
        await Assertions.Expect(page.Locator("#header-sync")).ToHaveAttributeAsync("data-state", "current");
        await Assertions.Expect(page.Locator("#sync-now")).ToHaveCountAsync(0);
        var toolbarBounds = await page.Locator(".calendar-toolbar").BoundingBoxAsync();
        var switcherBounds = await page.Locator("#view-switcher").BoundingBoxAsync();
        var headingBounds = await page.Locator(".period-heading").BoundingBoxAsync();
        var navigationBounds = await page.Locator(".period-navigation").BoundingBoxAsync();
        var toolsBounds = await page.Locator(".agenda-tools").BoundingBoxAsync();
        toolbarBounds.ShouldNotBeNull();
        switcherBounds.ShouldNotBeNull();
        headingBounds.ShouldNotBeNull();
        navigationBounds.ShouldNotBeNull();
        toolsBounds.ShouldNotBeNull();
        var toolbarCenters = new[]
        {
            switcherBounds.Y + switcherBounds.Height / 2,
            headingBounds.Y + headingBounds.Height / 2,
            navigationBounds.Y + navigationBounds.Height / 2,
            toolsBounds.Y + toolsBounds.Height / 2
        };
        (toolbarCenters.Max() - toolbarCenters.Min()).ShouldBeLessThan(8);
        await Assertions.Expect(page.GetByText("Private appointment", new() { Exact = true })).ToBeVisibleAsync();
        await page.Locator("#calendar-filter").ClickAsync();
        await Assertions.Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Choose calendars" })).ToBeVisibleAsync();
        await page.Locator("input[data-calendar-id=personal]").UncheckAsync();
        await Assertions.Expect(page.GetByText("Private appointment", new() { Exact = true })).ToHaveCountAsync(0);
        await Assertions.Expect(page.Locator("#calendar-filter")).ToContainTextAsync("1/2");
        await page.Locator("#calendars-dialog .dialog-close").ClickAsync();
        var syncRequestTask = page.WaitForRequestAsync(request => request.Method == "POST" && request.Url.EndsWith("/api/sync", StringComparison.Ordinal));
        await page.Locator("#header-sync").ClickAsync();
        await syncRequestTask;
        await Assertions.Expect(page.GetByRole(AriaRole.Button, new() { Name = "Week" })).ToHaveAttributeAsync("aria-pressed", "true");
        await Assertions.Expect(page.GetByRole(AriaRole.Button, new() { Name = "Edit Design review" })).ToBeVisibleAsync();
        await page.ScreenshotAsync(new PageScreenshotOptions { Path = "/tmp/linux-icloud-calendar-week.png", FullPage = true });
        await page.GetByRole(AriaRole.Button, new() { Name = "Day", Exact = true }).ClickAsync();
        await Assertions.Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Design review" })).ToBeVisibleAsync();
        await Assertions.Expect(page.GetByText("Studio · 1h")).ToBeVisibleAsync();
        await Assertions.Expect(page.Locator("#events").GetByText("Work", new() { Exact = true })).ToBeVisibleAsync();
        await Assertions.Expect(page.Locator("#connect-button")).ToContainTextAsync("2 calendars connected");

        await page.Locator("#import-events").ClickAsync();
        await Assertions.Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Add an .ics file" })).ToBeVisibleAsync();
        await page.Locator("select[name=destinationCalendarId]").SelectOptionAsync("personal");
        await page.Locator("input[type=file]").SetInputFilesAsync(new FilePayload
        {
            Name = "appointments.ics",
            MimeType = "text/calendar",
            Buffer = System.Text.Encoding.UTF8.GetBytes("BEGIN:VCALENDAR\r\nVERSION:2.0\r\nBEGIN:VEVENT\r\nUID:imported@example.com\r\nDTSTART:20260824T090000Z\r\nDTEND:20260824T100000Z\r\nSUMMARY:Imported\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n")
        });
        var importRequestTask = page.WaitForRequestAsync(request => request.Method == "POST" && request.Url.EndsWith("/api/events/import", StringComparison.Ordinal));
        await page.GetByRole(AriaRole.Button, new() { Name = "Import events", Exact = true }).ClickAsync();
        var importBody = (await importRequestTask).PostData ?? string.Empty;
        importBody.ShouldContain("name=\"calendarId\"");
        importBody.ShouldContain("personal");
        importBody.ShouldContain("appointments.ics");
        await Assertions.Expect(page.Locator("#import-form .form-status")).ToHaveTextAsync("Imported 1 event into iCloud.");
        await Assertions.Expect(page.Locator("#import-dialog")).ToBeHiddenAsync(new() { Timeout = 2000 });

        await page.GetByRole(AriaRole.Button, new() { Name = "Edit Design review" }).ClickAsync();
        await Assertions.Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Update event" })).ToBeVisibleAsync();
        await Assertions.Expect(page.Locator("input[name=title]")).ToHaveValueAsync("Design review");
        await Assertions.Expect(page.Locator("select[name=calendarId]")).ToBeDisabledAsync();
        await Assertions.Expect(page.Locator("#event-repeat")).ToBeHiddenAsync();
        await page.Locator("#event-dialog").ScreenshotAsync(new LocatorScreenshotOptions { Path = "/tmp/linux-icloud-event-update-desktop.png" });
        await page.Locator("input[name=title]").FillAsync("Updated design review");
        var updateRequestTask = page.WaitForRequestAsync(request => request.Method == "PUT" && request.Url.EndsWith("/api/events", StringComparison.Ordinal));
        await page.GetByRole(AriaRole.Button, new() { Name = "Save changes" }).ClickAsync();
        var updateRequest = await updateRequestTask;
        var updateBody = updateRequest.PostData ?? string.Empty;
        updateBody.ShouldContain("\"resourceId\":\"design-review.ics\"");
        updateBody.ShouldContain("\"originalStartsAt\"");
        updateBody.ShouldContain("\"title\":\"Updated design review\"");
        await Assertions.Expect(page.Locator("#event-form .form-status")).ToHaveTextAsync("Updated in iCloud.");
        await Assertions.Expect(page.Locator("#event-dialog")).ToBeHiddenAsync(new() { Timeout = 2000 });

        await page.GetByRole(AriaRole.Button, new() { Name = "Edit Design review" }).ClickAsync();
        await Assertions.Expect(page.GetByRole(AriaRole.Button, new() { Name = "Delete event" })).ToBeVisibleAsync();
        page.Dialog += async (_, dialog) => await dialog.AcceptAsync();
        var deleteRequestTask = page.WaitForRequestAsync(request => request.Method == "DELETE" && request.Url.EndsWith("/api/events", StringComparison.Ordinal));
        await page.GetByRole(AriaRole.Button, new() { Name = "Delete event" }).ClickAsync();
        var deleteRequest = await deleteRequestTask;
        var deleteBody = deleteRequest.PostData ?? string.Empty;
        deleteBody.ShouldContain("\"resourceId\":\"design-review.ics\"");
        deleteBody.ShouldContain("\"originalStartsAt\"");
        await Assertions.Expect(page.Locator("#event-form .form-status")).ToHaveTextAsync("Deleted from iCloud.");
        await Assertions.Expect(page.Locator("#event-dialog")).ToBeHiddenAsync(new() { Timeout = 2000 });

        await page.Locator("#create-event").ClickAsync();
        var eventDialog = page.Locator("#event-dialog");
        await Assertions.Expect(eventDialog).ToBeVisibleAsync();
        await Assertions.Expect(page.Locator("#event-delete")).ToBeHiddenAsync();
        await Assertions.Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Add to calendar" })).ToBeVisibleAsync();
        await Assertions.Expect(page.Locator("input[name=startsAt]")).Not.ToHaveValueAsync(string.Empty);
        await Assertions.Expect(page.Locator("input[name=endsAt]")).Not.ToHaveValueAsync(string.Empty);
        var dialogBounds = await eventDialog.BoundingBoxAsync();
        dialogBounds.ShouldNotBeNull();
        dialogBounds.Width.ShouldBeGreaterThan(620);
        dialogBounds.Height.ShouldBeLessThanOrEqualTo(1000 - 32);
        await eventDialog.ScreenshotAsync(new LocatorScreenshotOptions { Path = "/tmp/linux-icloud-event-editor-desktop.png" });

        await page.Locator("input[name=location]").FillAsync("89 Bath Road");
        await Assertions.Expect(page.Locator("#address-suggestions [role=option]")).ToContainTextAsync("Tesco Express");
        await eventDialog.ScreenshotAsync(new LocatorScreenshotOptions { Path = "/tmp/linux-icloud-event-editor-address.png" });
        await page.Locator("input[name=location]").PressAsync("ArrowDown");
        await page.Locator("input[name=location]").PressAsync("Enter");
        await Assertions.Expect(page.Locator("input[name=location]")).ToHaveValueAsync("Tesco Express, 89 Bath Road, Bristol");
        await Assertions.Expect(page.Locator("#event-map .map-preview")).ToBeVisibleAsync();
        await Assertions.Expect(page.Locator("#event-map .map-tiles img")).ToHaveCountAsync(8);
        await Assertions.Expect(page.Locator("#event-map .map-open")).ToHaveAttributeAsync("href", new System.Text.RegularExpressions.Regex("^https://www\\.openstreetmap\\.org/\\?mlat=51\\.4416"));
        await eventDialog.ScreenshotAsync(new LocatorScreenshotOptions { Path = "/tmp/linux-icloud-event-editor-map.png" });
        await page.Locator("input[name=title]").FillAsync("All-day planning");
        await page.Locator(".all-day-toggle").ClickAsync();
        await Assertions.Expect(page.Locator("#event-end-field")).ToBeHiddenAsync();
        await Assertions.Expect(page.Locator("#start-label")).ToHaveTextAsync("Date");
        await Assertions.Expect(page.Locator("input[name=endsAt]")).ToBeDisabledAsync();
        await Assertions.Expect(page.Locator("#repeat-until-field")).ToBeHiddenAsync();
        await page.Locator("select[name=repeat]").SelectOptionAsync("weekly");
        await Assertions.Expect(page.Locator("#repeat-until-field")).ToBeVisibleAsync();
        var repeatUntil = DateTime.Today.AddYears(1).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        await page.Locator("input[name=repeatUntil]").FillAsync(repeatUntil);
        await eventDialog.ScreenshotAsync(new LocatorScreenshotOptions { Path = "/tmp/linux-icloud-event-editor-repeat.png" });
        var createRequestTask = page.WaitForRequestAsync(request => request.Method == "POST" && request.Url.EndsWith("/api/events", StringComparison.Ordinal));
        await page.Locator("#event-submit").ClickAsync();
        var createRequest = await createRequestTask;
        var createBody = createRequest.PostData ?? string.Empty;
        createBody.ShouldContain("\"title\":\"All-day planning\"");
        createBody.ShouldContain("\"isAllDay\":true");
        createBody.ShouldContain("\"repeat\":\"weekly\"");
        createBody.ShouldContain($"\"repeatUntil\":\"{repeatUntil}\"");
        createBody.ShouldContain("\"timeZone\":");
        await Assertions.Expect(page.Locator("#event-form .form-status")).ToHaveTextAsync("Added to iCloud.");
        await Assertions.Expect(eventDialog).ToBeHiddenAsync();

        await page.Locator("#connect-button").ClickAsync();
        await Assertions.Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Manage iCloud" })).ToBeVisibleAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Change password" }).ClickAsync();
        await Assertions.Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Change credentials" })).ToBeVisibleAsync();
        await Assertions.Expect(page.Locator("input[name=userName]")).ToHaveValueAsync("person@example.com");
        await Assertions.Expect(page.Locator("input[name=appSpecificPassword]")).ToHaveValueAsync(string.Empty);

        await page.GetByRole(AriaRole.Button, new() { Name = "Close" }).ClickAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Week", Exact = true }).ClickAsync();
        var thisWeekTitle = await page.Locator("#agenda-title").TextContentAsync();
        await page.Locator("#next-period").ClickAsync();
        await Assertions.Expect(page.Locator("#agenda-title")).Not.ToHaveTextAsync(thisWeekTitle!);
        await page.Locator("#today-button").ClickAsync();
        await Assertions.Expect(page.Locator("#agenda-title")).ToHaveTextAsync(thisWeekTitle!);
        await page.GetByRole(AriaRole.Button, new() { Name = "Month", Exact = true }).ClickAsync();
        await Assertions.Expect(page.Locator(".month-cells .month-day")).ToHaveCountAsync(42);
        await page.ScreenshotAsync(new PageScreenshotOptions { Path = "/tmp/linux-icloud-calendar-month.png", FullPage = true });
        await page.Locator(".month-day.is-today .month-date").ClickAsync();
        await Assertions.Expect(page.Locator("#agenda-title")).ToHaveTextAsync("Today");
        await page.GetByRole(AriaRole.Button, new() { Name = "Week", Exact = true }).ClickAsync();

        await page.SetViewportSizeAsync(390, 844);
        await page.ReloadAsync(new PageReloadOptions { WaitUntil = WaitUntilState.NetworkIdle });
        await Assertions.Expect(page.GetByRole(AriaRole.Button, new() { Name = "Week" })).ToHaveAttributeAsync("aria-pressed", "true");
        await Assertions.Expect(page.Locator("#header-sync")).ToBeVisibleAsync();
        await Assertions.Expect(page.Locator("#app-version")).ToBeVisibleAsync();
        await Assertions.Expect(page.GetByText("AT A GLANCE", new() { Exact = true })).ToHaveCountAsync(0);
        await page.ScreenshotAsync(new PageScreenshotOptions { Path = "/tmp/linux-icloud-calendar-week-mobile.png", FullPage = true });
        var greetingBounds = await page.Locator("#greeting").BoundingBoxAsync();
        var connectBounds = await page.Locator("#connect-button").BoundingBoxAsync();
        greetingBounds.ShouldNotBeNull();
        connectBounds.ShouldNotBeNull();
        Math.Abs(
            greetingBounds.Y + greetingBounds.Height / 2
            - (connectBounds.Y + connectBounds.Height / 2)).ShouldBeLessThan(8);
        connectBounds.Width.ShouldBeGreaterThan(60);
        var hasPageOverflow = await page.EvaluateAsync<bool>(
            "document.documentElement.scrollWidth > document.documentElement.clientWidth");
        hasPageOverflow.ShouldBeFalse();
        // A week that spans two months has the longest heading; it must wrap rather than widen the page.
        (await page.EvaluateAsync<bool>(
            "(() => { const title = document.querySelector('#agenda-title'); const shown = title.textContent; title.textContent = 'September 28 – October 4, 2027'; const overflows = document.documentElement.scrollWidth > document.documentElement.clientWidth; title.textContent = shown; return overflows; })()")).ShouldBeFalse();

        await page.SetViewportSizeAsync(800, 900);
        await page.ReloadAsync(new PageReloadOptions { WaitUntil = WaitUntilState.NetworkIdle });
        var compactSwitcherBounds = await page.Locator("#view-switcher").BoundingBoxAsync();
        var compactHeadingBounds = await page.Locator(".period-heading").BoundingBoxAsync();
        compactSwitcherBounds.ShouldNotBeNull();
        compactHeadingBounds.ShouldNotBeNull();
        compactHeadingBounds.Y.ShouldBeGreaterThan(compactSwitcherBounds.Y + compactSwitcherBounds.Height);
        (await page.EvaluateAsync<bool>(
            "document.documentElement.scrollWidth > document.documentElement.clientWidth")).ShouldBeFalse();

        await page.SetViewportSizeAsync(390, 844);
        await page.ReloadAsync(new PageReloadOptions { WaitUntil = WaitUntilState.NetworkIdle });
        await page.Locator("#create-event").ClickAsync();
        await Assertions.Expect(page.Locator("#event-dialog")).ToBeVisibleAsync();
        await Assertions.Expect(page.Locator("#event-form .form-status")).ToBeEmptyAsync();
        await page.Locator("#event-dialog").ScreenshotAsync(new LocatorScreenshotOptions
        {
            Path = "/tmp/linux-icloud-event-editor-mobile.png"
        });
        var mobileDialogBounds = await page.Locator("#event-dialog").BoundingBoxAsync();
        mobileDialogBounds.ShouldNotBeNull();
        mobileDialogBounds.Width.ShouldBeLessThanOrEqualTo(390);
        mobileDialogBounds.Height.ShouldBeLessThanOrEqualTo(828);
        await Assertions.Expect(page.Locator("#event-form button[type=submit]")).ToBeVisibleAsync();
        await page.Locator("input[name=location]").FillAsync("89 Bath Road");
        await Assertions.Expect(page.Locator("#address-suggestions [role=option]")).ToContainTextAsync("Tesco Express");
        await page.Locator("#event-dialog").ScreenshotAsync(new LocatorScreenshotOptions
        {
            Path = "/tmp/linux-icloud-event-editor-address-mobile.png"
        });

        _browserErrors.ShouldBeEmpty();
    }

    public async Task InitializeAsync()
    {
        var externalUri = Environment.GetEnvironmentVariable("CALENDAR_E2E_BASE_URL");
        if (string.IsNullOrWhiteSpace(externalUri))
        {
            var port = ReserveLoopbackPort();
            _applicationUri = new Uri($"http://127.0.0.1:{port}/");
            _server = StartApplication(port);
        }
        else
        {
            _applicationUri = new Uri(externalUri, UriKind.Absolute);
            if (!_applicationUri.IsLoopback)
            {
                throw new InvalidOperationException("Browser tests may target only a loopback application URL.");
            }
        }

        await WaitUntilHealthyAsync(_applicationUri);

        _playwright = await Playwright.CreateAsync();
        var localChromium = File.Exists("/usr/bin/chromium") ? "/usr/bin/chromium" : null;
        _browser = await _playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = true,
            ExecutablePath = localChromium,
            Args = ["--no-sandbox"]
        });
    }

    public async Task DisposeAsync()
    {
        if (_browser is not null)
        {
            await _browser.DisposeAsync();
        }

        _playwright?.Dispose();
        if (_server is { HasExited: false })
        {
            _server.Kill(entireProcessTree: true);
            await _server.WaitForExitAsync();
        }

        _server?.Dispose();
        if (File.Exists(_databasePath))
        {
            File.Delete(_databasePath);
        }
    }

    private static async Task MockLocalApiAsync(IPage page, bool offerUpdate = false)
    {
        var updateStarted = false;
        await page.RouteAsync("**/api/sync", route => route.FulfillAsync(new RouteFulfillOptions
        {
            ContentType = "application/json",
            Body = "{\"succeeded\":true}"
        }));
        await page.RouteAsync("**/api/update/install", route =>
        {
            updateStarted = true;
            return route.FulfillAsync(new RouteFulfillOptions
            {
                Status = 202,
                ContentType = "application/json",
                Body = "{\"updating\":true,\"latestVersion\":\"1.2.0\"}"
            });
        });
        await page.RouteAsync("**/api/update", route => route.FulfillAsync(new RouteFulfillOptions
        {
            ContentType = "application/json",
            Body = offerUpdate && !updateStarted
                ? "{\"currentVersion\":\"1.1.0\",\"latestVersion\":\"1.2.0\",\"updateAvailable\":true,\"releaseUrl\":\"https://github.com/azeem-yousaf/linux-ical/releases/tag/v1.2.0\"}"
                : "{\"currentVersion\":\"1.2.0\",\"latestVersion\":\"1.2.0\",\"updateAvailable\":false,\"releaseUrl\":\"https://github.com/azeem-yousaf/linux-ical/releases/tag/v1.2.0\"}"
        }));
        await page.RouteAsync("**/api/accounts", route => route.FulfillAsync(new RouteFulfillOptions
        {
            ContentType = "application/json",
            Body = """
                [{"id":"account-1","userName":"person@example.com","calendars":[{"id":"work","displayName":"Work","color":"#79e6c4","isEnabled":true},{"id":"personal","displayName":"Personal","color":"#af52de","isEnabled":true}]}]
                """
        }));
        await page.RouteAsync("**/api/sync/status", route => route.FulfillAsync(new RouteFulfillOptions
        {
            ContentType = "application/json",
            Body = $"[{{\"accountId\":\"account-1\",\"attemptedAt\":\"{DateTimeOffset.Now.AddMinutes(-2):O}\",\"succeeded\":true,\"calendars\":[]}}]"
        }));
        await page.RouteAsync("**/api/locations?*", route => route.FulfillAsync(new RouteFulfillOptions
        {
            ContentType = "application/json",
            Body = "[{\"label\":\"Tesco Express, 89 Bath Road, Bristol\",\"primary\":\"Tesco Express\",\"secondary\":\"89 Bath Road, Bristol\"}]"
        }));
        await page.RouteAsync("**/api/locations/coordinates?*", route => route.FulfillAsync(new RouteFulfillOptions
        {
            ContentType = "application/json",
            Body = "{\"latitude\":51.4416,\"longitude\":-2.5659,\"zoom\":16}"
        }));
        await page.RouteAsync("**/api/map/tiles/**", route => route.FulfillAsync(new RouteFulfillOptions
        {
            ContentType = "image/png",
            BodyBytes = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==")
        }));
        await page.RouteAsync("**/api/events/import", route => route.FulfillAsync(new RouteFulfillOptions
        {
            Status = 200,
            ContentType = "application/json",
            Body = "{\"imported\":1}"
        }));
        await page.RouteAsync("**/api/events", route => route.FulfillAsync(new RouteFulfillOptions
        {
            Status = 200,
            ContentType = "application/json",
            Body = "{\"updated\":true}"
        }));
        await page.RouteAsync("**/api/widget/agenda?*", async route =>
        {
            var startsAt = DateTimeOffset.Now.Date.AddHours(10);
            var body = $$"""
                {"events":[{"id":"event-1","resourceId":"design-review.ics","originalStartsAt":"{{startsAt:O}}","calendarId":"work","calendarName":"Work","color":"#79e6c4","title":"Design review","startsAt":"{{startsAt:O}}","endsAt":"{{startsAt.AddHours(1):O}}","isAllDay":false,"location":"Studio","description":"Review the new calendar"},{"id":"event-2","resourceId":"private.ics","originalStartsAt":"{{startsAt.AddHours(2):O}}","calendarId":"personal","calendarName":"Personal","color":"#af52de","title":"Private appointment","startsAt":"{{startsAt.AddHours(2):O}}","endsAt":"{{startsAt.AddHours(3):O}}","isAllDay":false}]}
                """;
            await route.FulfillAsync(new RouteFulfillOptions { ContentType = "application/json", Body = body });
        });
    }

    private Process StartApplication(int port)
    {
        var dotnetHost = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet";
        var startInfo = new ProcessStartInfo(dotnetHost, $"\"{typeof(Program).Assembly.Location}\"")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        startInfo.Environment["ASPNETCORE_URLS"] = $"http://127.0.0.1:{port}";
        startInfo.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";
        startInfo.Environment["Calendar__DatabasePath"] = _databasePath;
        return Process.Start(startInfo) ?? throw new InvalidOperationException("Could not start the calendar web application.");
    }

    private static int ReserveLoopbackPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private static async Task WaitUntilHealthyAsync(Uri applicationUri)
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(1) };
        var healthUri = new Uri(applicationUri, "health");
        for (var attempt = 0; attempt < 50; attempt++)
        {
            try
            {
                using var response = await client.GetAsync(healthUri);
                if (response.IsSuccessStatusCode)
                {
                    return;
                }
            }
            catch (HttpRequestException)
            {
            }
            catch (TaskCanceledException)
            {
            }

            await Task.Delay(100);
        }

        throw new TimeoutException("The calendar application did not become healthy for browser testing.");
    }
}
