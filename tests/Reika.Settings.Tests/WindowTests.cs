// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Diagnostics;
using System.Reflection;
using Reika.Services.Tests;
using Reika.UI.Tests;

namespace Reika.Settings.Tests;

/// <summary>
/// The app in the headless compositor, in folders of the test's own. Set
/// <c>REIKA_SHOTS</c> to a folder to keep screenshots of every page in both
/// themes, both languages, and at 100 % and 150 %, and <c>REIKA_SETTINGS</c>
/// to test another build of the app, such as the NativeAOT one.
/// <c>REIKA_SHOTS_PAGE</c> takes the pictures of one page only.
/// </summary>
public sealed class WindowTests
{
    static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);

    /// <summary>The app: <c>REIKA_SETTINGS</c> (the NativeAOT build, for one), or this build's.</summary>
    static string App => Path.GetFullPath(Environment.GetEnvironmentVariable("REIKA_SETTINGS") is { Length: > 0 } app ? app
        : typeof(WindowTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "Settings").Value!);

    public static TheoryData<string, string, string, string> Looks => new()
    {
        { "appearance", "night", "en-US", "1280x800" },
        { "appearance", "smog", "en-US", "1280x800" },
        { "appearance", "night", "ja-JP", "1280x800" },
        { "appearance", "smog", "ja-JP", "1920x1200*1.5" },
        { "input", "night", "en-US", "1280x800" },
        { "input", "smog", "en-US", "1920x1200" },
        { "input", "night", "ja-JP", "1920x1200" },
        { "input", "smog", "ja-JP", "1920x1200*1.5" },
        { "displays", "night", "en-US", "1280x800+2560x1440" },
        { "displays", "smog", "en-US", "1920x1200+1280x800*1.5" },
        { "displays", "night", "ja-JP", "1920x1200*1.5+2560x1440" },
        { "displays", "smog", "ja-JP", "1920x1200" },
        { "panel", "night", "en-US", "1280x800" },
        { "panel", "smog", "ja-JP", "1920x1200*1.5" },
        { "windows", "smog", "en-US", "1280x800" },
        { "windows", "night", "ja-JP", "1920x1200*1.5" },
        { "sound", "night", "en-US", "1280x800" },
        { "sound", "smog", "ja-JP", "1920x1200*1.5" },
        { "power", "smog", "en-US", "1280x800" },
        { "power", "night", "ja-JP", "1920x1200*1.5" },
        { "region", "night", "en-US", "1280x800" },
        { "region", "smog", "ja-JP", "1920x1200*1.5" },
        { "users", "night", "en-US", "1280x800" },
        { "users", "smog", "ja-JP", "1920x1200*1.5" },
        { "datetime", "night", "en-US", "1280x800" },
        { "datetime", "smog", "ja-JP", "1920x1200*1.5" },
        { "network", "night", "en-US", "1280x800" },
        { "network", "smog", "ja-JP", "1920x1200*1.5" },
        { "bluetooth", "night", "en-US", "1280x800" },
        { "bluetooth", "smog", "ja-JP", "1920x1200*1.5" },
    };

    /// <summary>The compositor's settings for the tests: the app may arrange displays, as Reika's session allows.</summary>
    static string Settings => $"[privileged]\n\"{App}\" = [\"outputs\"]\n";

    /// <summary>The page, and for a page taller than the window, the window maximized.</summary>
    [Theory]
    [MemberData(nameof(Looks))]
    public async Task TheWindowOpensOnItsPage(string page, string theme, string language, string output)
    {
        var program = HeadlessCompositor.Program;
        Assert.SkipWhen(program is null, "No reika-comp: set REIKA_COMP, or build the reika-comp checkout beside this one.");
        var shots = Environment.GetEnvironmentVariable("REIKA_SHOTS") is { Length: > 0 } keep ? keep : null;
        Assert.SkipWhen(Environment.GetEnvironmentVariable("REIKA_SHOTS_PAGE") is { Length: > 0 } only && only != page, "Pictures of another page.");
        var name = $"{page}-{theme}-{language}-{output.Replace('*', '@')}";
        var shot = shots is null ? "" : $"screenshot {Path.Combine(shots, $"{name}.png")}";
        var maximized = shots is null || page is not ("input" or "displays" or "panel" or "windows" or "power" or "region") ? "" : $"""
            button 0 maximize
            wait 1500
            screenshot {Path.Combine(shots, $"{name}-maximized.png")}
            {(page == "input" && output == "1920x1200" ? $"click 540 159\nwait 1000\nscreenshot {Path.Combine(shots, $"{name}-picker.png")}" : "")}
            """;
        // The password's dialog, by its button.
        if (shots is not null && page == "users" && output == "1280x800")
            maximized = $"click 668 435\nwait 1000\nkey 30\nwait 300\nscreenshot {Path.Combine(shots, $"{name}-password.png")}";
        // The fingerprints are below.
        if (shots is not null && page == "users")
            maximized += $"\nwait 1500\nkey esc\nwait 500\nbutton 0 maximize\nwait 1500\nscreenshot {Path.Combine(shots, $"{name}-maximized.png")}\nwait 1500";
        using var comp = await HeadlessCompositor.StartAsync(program!, outputs: output.Split('+'), script: $"""
            wait-windows 1 30000
            wait 2500
            {shot}
            {maximized}
            wait 60000
            """, settings: Settings);
        // Sound: a private PipeWire with devices. Power: a laptop's services on a private bus.
        await using var audio = page == "sound" && PrivateAudio.Available ? await PrivateAudio.StartAsync() : null;
        if (audio is not null)
        {
            await audio.AddDevicesAsync();
            audio.Pactl("load-module", "module-null-sink", "sink_name=other_out", "sink_properties=device.description=Headphones");
            audio.Pactl("set-sink-volume", "test_out", "60%", "75%");
        }
        await using var bus = page is "power" or "datetime" or "network" or "bluetooth" or "users" && PrivateBus.Daemon is not null ? await PrivateBus.StartAsync() : null;
        using var standIns = bus is null ? null : await StandIns(page, bus.Address);
        string[] services = [.. audio is null ? [] : new[] { "--audio-server", audio.Server }, .. bus is null ? [] : new[] { "--power-bus", bus.Address }];
        var (app, output_) = Start(comp, ["--session-bus", "none", "--page", page, "--theme", theme, "--language", language, .. services]);
        try
        {
            await WaitFor(output_, app, l => l == $"page {page}");
            await Task.Delay(TimeSpan.FromSeconds(maximized.Length > 0 ? 8 : 4), TestContext.Current.CancellationToken);
            Assert.False(app.HasExited, string.Join('\n', output_));
            lock (output_)
                Assert.DoesNotContain(output_, l => l.StartsWith("stderr: ", StringComparison.Ordinal) || l.StartsWith("mistake: ", StringComparison.Ordinal)
                    || l.StartsWith("xkb: ", StringComparison.Ordinal) || l.StartsWith("displays: the compositor does not", StringComparison.Ordinal));
            if (page == "displays")
                await WaitFor(output_, app, l => l == "displays: ready");
        }
        finally
        {
            Stop(app);
        }
    }

    public static TheoryData<string> Pages => ["appearance", "input", "displays", "panel", "windows", "sound", "power", "region", "datetime", "network", "bluetooth", "users"];

    /// <summary>
    /// Every text of the page in the pseudo-locale: translated (accented, in
    /// brackets, a third longer) and whole (see Reika.UI's TextAudit). Data,
    /// such as theme and device names, is marked as such and left out.
    /// <c>REIKA_SHOTS_LANGUAGE</c> checks another language, for cut-off text
    /// only; with <c>REIKA_SHOTS</c>, each page's texts are kept there.
    /// </summary>
    [Theory]
    [MemberData(nameof(Pages))]
    public async Task EveryTextIsTranslatedAndFits(string page)
    {
        var program = HeadlessCompositor.Program;
        Assert.SkipWhen(program is null, "No reika-comp: set REIKA_COMP, or build the reika-comp checkout beside this one.");
        using var comp = await HeadlessCompositor.StartAsync(program!, outputs: ["1280x800"], script: "wait 60000", settings: Settings);
        await using var audio = page == "sound" && PrivateAudio.Available ? await PrivateAudio.StartAsync() : null;
        if (audio is not null)
            await audio.AddDevicesAsync();
        await using var bus = page is "power" or "datetime" or "network" or "bluetooth" or "users" && PrivateBus.Daemon is not null ? await PrivateBus.StartAsync() : null;
        using var standIns = bus is null ? null : await StandIns(page, bus.Address);
        string[] services = [.. audio is null ? [] : new[] { "--audio-server", audio.Server }, .. bus is null ? [] : new[] { "--power-bus", bus.Address }];
        // The pseudo-locale, or another language for its list of texts.
        var language = Environment.GetEnvironmentVariable("REIKA_SHOTS_LANGUAGE") is { Length: > 0 } other ? other : "qps-ploc";
        var (app, output) = Start(comp, ["--session-bus", "none", "--page", page, "--language", language, .. services],
            new Dictionary<string, string> { [Reika.UI.TextAudit.Variable] = "1" });
        try
        {
            await WaitFor(output, app, l => l == $"page {page}");
            // Several rounds of the check, after the page has its values.
            await Task.Delay(TimeSpan.FromSeconds(4), TestContext.Current.CancellationToken);
            Assert.False(app.HasExited, string.Join('\n', output));
            string[] texts;
            lock (output)
                texts = [.. output.Where(l => l.StartsWith("text: ", StringComparison.Ordinal))];
            if (Environment.GetEnvironmentVariable("REIKA_SHOTS") is { Length: > 0 } keep)
                File.WriteAllLines(Path.Combine(keep, $"settings-{page}-texts.txt"), texts);
            Assert.NotEmpty(texts);
            Assert.DoesNotContain(texts, l => l.StartsWith("text: cut ", StringComparison.Ordinal));
            if (language == "qps-ploc")
                Assert.DoesNotContain(texts, l => l.StartsWith("text: plain ", StringComparison.Ordinal));
        }
        finally
        {
            Stop(app);
        }
    }

    /// <summary>
    /// A finger added with the keyboard, from the choice to the end. Every
    /// text of the dialog is translated and whole. Screenshots of each step
    /// with <c>REIKA_SHOTS</c>.
    /// </summary>
    [Theory]
    [InlineData("en-US", "night", "1280x800")]
    [InlineData("ja-JP", "smog", "1920x1200*1.5")]
    [InlineData("qps-ploc", "night", "1280x800")]
    public async Task AFingerIsAdded(string language, string theme, string output)
    {
        // As in CI: the page never shows root, so it looks different there.
        Assert.SkipWhen(You("").Uid == 0, "Runs as root.");
        var program = HeadlessCompositor.Program;
        Assert.SkipWhen(program is null, "No reika-comp: set REIKA_COMP, or build the reika-comp checkout beside this one.");
        Assert.SkipWhen(PrivateBus.Daemon is null, "No dbus-daemon.");
        var shots = Environment.GetEnvironmentVariable("REIKA_SHOTS") is { Length: > 0 } keep ? keep : null;
        string Shot(string name) => shots is null ? "" : $"screenshot {Path.Combine(shots, $"finger-{language}-{name}.png")}\nwait 1500";
        // Maximized, the button is in view: the dialog's list, Cancel, Start.
        using var comp = await HeadlessCompositor.StartAsync(program!, outputs: [output], script: $"""
            wait-windows 1 30000
            wait 2000
            button 0 maximize
            wait 1000
            click 440 572
            wait 1000
            {Shot("choose")}
            key tab
            key tab
            key enter
            wait 2500
            {Shot("touch")}
            wait 120000
            """, settings: Settings);
        await using var bus = await PrivateBus.StartAsync();
        using var connection = new Tmds.DBus.Protocol.DBusConnection(bus.Address);
        await connection.ConnectAsync();
        var accounts = new AccountStandIn(connection);
        accounts.Users.Add(You("Case Operator"));
        connection.AddMethodHandler(accounts);
        await connection.RequestNameAsync(AccountStandIn.Name);
        var reader = new FingerprintStandIn(connection) { Statuses = ["enroll-stage-passed"] };
        reader.Knows("left-thumb");
        reader.Knows("left-index-finger");
        connection.AddMethodHandler(reader);
        await connection.RequestNameAsync(FingerprintStandIn.Name);
        var (app, said) = Start(comp, ["--session-bus", "none", "--page", "users", "--theme", theme, "--language", language, "--power-bus", bus.Address],
            new Dictionary<string, string> { [Reika.UI.TextAudit.Variable] = "1" });
        try
        {
            await WaitFor(said, app, l => l == "dialog FingerDialog");
            var started = Stopwatch.StartNew();
            while (!reader.Running)
            {
                Assert.True(started.Elapsed < TimeSpan.FromSeconds(20), string.Join('\n', said));
                await Task.Delay(50, TestContext.Current.CancellationToken);
            }
            // Time for the picture, and for the check of the texts.
            await Task.Delay(TimeSpan.FromSeconds(shots is null ? 2 : 5), TestContext.Current.CancellationToken);
            reader.Say("enroll-stage-passed");
            reader.Say("enroll-completed");
            await WaitFor(said, app, l => l == "page users: add a finger: Done");
            await Task.Delay(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);
            lock (said)
            {
                Assert.DoesNotContain(said, l => l.StartsWith("text: cut ", StringComparison.Ordinal) || l.StartsWith("stderr: ", StringComparison.Ordinal));
                if (language == "qps-ploc")
                    Assert.DoesNotContain(said, l => l.StartsWith("text: plain ", StringComparison.Ordinal));
            }
        }
        finally
        {
            Stop(app);
        }
    }

    const string TabBack = "key shift down\nkey tab\nkey shift up";

    /// <summary>A screenshot with <c>REIKA_SHOTS</c>; else only the time for it.</summary>
    static string UserShot(string language, string name) => Environment.GetEnvironmentVariable("REIKA_SHOTS") is { Length: > 0 } shots
        ? $"screenshot {Path.Combine(shots, $"user-{language}-{name}.png")}\nwait 1500" : "wait 600";

    /// <summary>A user added with the keyboard alone in the dialog.</summary>
    [Theory]
    [InlineData("en-US", "night", "1280x800")]
    [InlineData("ja-JP", "smog", "1920x1200*1.5")]
    [InlineData("qps-ploc", "night", "1280x800")]
    public Task AUserIsAdded(string language, string theme, string output) =>
        // Without a reader, the buttons are in view. Typed: a name, then "hi" twice.
        OnTheUsersPage(language, theme, output, $"""
            click 440 579
            wait 1000
            key 44
            key 24
            key 18
            key enter
            key enter
            key 35
            key 23
            key enter
            key 35
            key 23
            {UserShot(language, "add")}
            key enter
            """, "page users: add a user: Done",
            accounts => Assert.Contains(accounts.Users, u => u is { Login: "zoe", Name: "zoe", Type: 0, Hash: not null }));

    /// <summary>
    /// A user made standard, and deleted with their files after the second
    /// question, with the keyboard alone in the dialog.
    /// </summary>
    [Theory]
    [InlineData("en-US", "night", "1280x800")]
    [InlineData("ja-JP", "smog", "1920x1200*1.5")]
    [InlineData("qps-ploc", "night", "1280x800")]
    public Task AUserIsDeleted(string language, string theme, string output) =>
        OnTheUsersPage(language, theme, output, $"""
            click 800 529
            wait 1500
            {UserShot(language, "manage")}
            {TabBack}
            {TabBack}
            {TabBack}
            key enter
            wait 3000
            {TabBack}
            {TabBack}
            key enter
            wait 500
            {UserShot(language, "password")}
            key tab
            key tab
            key enter
            wait 500
            {TabBack}
            key enter
            wait 500
            {UserShot(language, "delete")}
            {TabBack}
            key 57
            key tab
            key tab
            key enter
            wait 500
            {UserShot(language, "files")}
            key tab
            key enter
            """, "page users: delete a user with files: Done",
            accounts =>
            {
                Assert.Equal(["operator", "dixie"], accounts.Users.Select(u => u.Login));
                Assert.Equal("DeleteUser with files", accounts.Calls[^1]);
                // Three back from "Close": the account type.
                Assert.Contains("SetAccountType", accounts.Calls);
            });

    /// <summary>
    /// Runs a script on the Users page with two other users, until the app
    /// says <paramref name="done"/>. Every text is translated and whole, and
    /// nobody's name is in the log.
    /// </summary>
    static async Task OnTheUsersPage(string language, string theme, string output, string script, string done, Action<AccountStandIn> check)
    {
        // As in CI: the page never shows root, so it looks different there.
        Assert.SkipWhen(You("").Uid == 0, "Runs as root.");
        var program = HeadlessCompositor.Program;
        Assert.SkipWhen(program is null, "No reika-comp: set REIKA_COMP, or build the reika-comp checkout beside this one.");
        Assert.SkipWhen(PrivateBus.Daemon is null, "No dbus-daemon.");
        using var comp = await HeadlessCompositor.StartAsync(program!, outputs: [output], script: $"""
            wait-windows 1 30000
            wait 2000
            button 0 maximize
            wait 1000
            {script}
            wait 120000
            """, settings: Settings);
        await using var bus = await PrivateBus.StartAsync();
        using var connection = new Tmds.DBus.Protocol.DBusConnection(bus.Address);
        await connection.ConnectAsync();
        var accounts = new AccountStandIn(connection);
        accounts.Users.Add(You("Case Operator"));
        accounts.Users.Add(new StandInUser { Uid = 60001, Login = "molly", Name = "Molly Millions", Type = 1 });
        accounts.Users.Add(new StandInUser { Uid = 60002, Login = "dixie", Name = "Dixie Flatline", Locked = true });
        connection.AddMethodHandler(accounts);
        await connection.RequestNameAsync(AccountStandIn.Name);
        connection.AddMethodHandler(new SessionsStandIn());
        await connection.RequestNameAsync(SessionsStandIn.Name);
        var (app, said) = Start(comp, ["--session-bus", "none", "--page", "users", "--theme", theme, "--language", language, "--power-bus", bus.Address],
            new Dictionary<string, string> { [Reika.UI.TextAudit.Variable] = "1" });
        try
        {
            await WaitFor(said, app, l => l == done);
            await Task.Delay(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);
            check(accounts);
            lock (said)
            {
                Assert.DoesNotContain(said, l => l.StartsWith("text: cut ", StringComparison.Ordinal) || l.StartsWith("stderr: ", StringComparison.Ordinal));
                if (language == "qps-ploc")
                    Assert.DoesNotContain(said, l => l.StartsWith("text: plain ", StringComparison.Ordinal));
                // Nobody's name is in the log.
                Assert.DoesNotContain(said, l => l.StartsWith("page users", StringComparison.Ordinal) && (l.Contains("zoe", StringComparison.Ordinal) || l.Contains("molly", StringComparison.OrdinalIgnoreCase)));
            }
        }
        finally
        {
            Stop(app);
        }
    }

    /// <summary>
    /// The time zone chosen with the keyboard: the page's clock is in it at
    /// once. The app's own zone comes from a file of the test's, which the
    /// stand-in replaces as timedated replaces <c>/etc/localtime</c>.
    /// </summary>
    [Theory]
    [InlineData("en-US", "night", "1280x800")]
    [InlineData("ja-JP", "smog", "1920x1200*1.5")]
    [InlineData("qps-ploc", "night", "1280x800")]
    public async Task ATimeZoneIsChosenAndInEffect(string language, string theme, string output)
    {
        var program = HeadlessCompositor.Program;
        Assert.SkipWhen(program is null, "No reika-comp: set REIKA_COMP, or build the reika-comp checkout beside this one.");
        Assert.SkipWhen(PrivateBus.Daemon is null, "No dbus-daemon.");
        var folder = Directory.CreateTempSubdirectory("reika-settings-zone-").FullName;
        var shots = Environment.GetEnvironmentVariable("REIKA_SHOTS") is { Length: > 0 } keep ? keep : folder;
        await using var bus = await PrivateBus.StartAsync();
        var (connection, time) = await Clock(bus.Address);
        using var _ = connection;
        var local = Path.Combine(folder, "localtime");
        void Use(string zone)
        {
            File.Delete(local);
            File.CreateSymbolicLink(local, "/usr/share/zoneinfo/" + zone);
        }
        Use("America/New_York");
        time.OnZone = Use;
        // Tab to Change, then type "kath".
        using var comp = await HeadlessCompositor.StartAsync(program!, outputs: [output], script: $"""
            wait-windows 1 30000
            wait 3000
            KEYS
            key enter
            wait 2500
            screenshot {Path.Combine(shots, $"zone-{language}-list.png")}
            key 37
            key 30
            key 20
            key 35
            wait 800
            screenshot {Path.Combine(shots, $"zone-{language}-found.png")}
            key enter
            wait 1200
            screenshot {Path.Combine(shots, $"zone-{language}-set.png")}
            wait 60000
            """.Replace("KEYS", string.Join("\n", Enumerable.Repeat("key tab\nwait 100", Tabs)), StringComparison.Ordinal), settings: Settings);
        var (app, said) = Start(comp, ["--session-bus", "none", "--page", "datetime", "--theme", theme, "--language", language, "--power-bus", bus.Address],
            new Dictionary<string, string> { [Reika.UI.TextAudit.Variable] = "1", ["TZ"] = local });
        try
        {
            await WaitFor(said, app, l => l == "page datetime: time zone: Done");
            Assert.Equal("Asia/Kathmandu", time.Zone);
            // Nepal is 45 minutes off every other clock of the test.
            string Now(int minutes) => DateTime.UtcNow.AddMinutes(345 + minutes).ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);
            await WaitFor(said, app, l => l.Contains(Now(0), StringComparison.Ordinal) || l.Contains(Now(-1), StringComparison.Ordinal));
            await Task.Delay(2500, TestContext.Current.CancellationToken);
            lock (said)
            {
                Assert.DoesNotContain(said, l => l.StartsWith("text: cut ", StringComparison.Ordinal));
                if (language == "qps-ploc")
                    Assert.DoesNotContain(said, l => l.StartsWith("text: plain ", StringComparison.Ordinal));
            }
        }
        finally
        {
            Stop(app);
            Directory.Delete(folder, recursive: true);
        }
    }

    // The search field, the twelve pages, the switch, and Change.
    const int Tabs = 15;

    /// <summary>
    /// With the keyboard: another network, joining it by itself, and
    /// forgetting it, which asks first.
    /// </summary>
    [Theory]
    [InlineData("en-US", "night", "1280x800")]
    [InlineData("ja-JP", "smog", "1920x1200*1.5")]
    [InlineData("qps-ploc", "night", "1280x800")]
    public async Task ANetworkIsForgotten(string language, string theme, string output)
    {
        var program = HeadlessCompositor.Program;
        Assert.SkipWhen(program is null, "No reika-comp: set REIKA_COMP, or build the reika-comp checkout beside this one.");
        Assert.SkipWhen(PrivateBus.Daemon is null, "No dbus-daemon.");
        var shots = Environment.GetEnvironmentVariable("REIKA_SHOTS") is { Length: > 0 } keep ? keep : null;
        string Shot(string name) => shots is null ? "" : $"screenshot {Path.Combine(shots, $"network-{language}-{name}.png")}";
        await using var bus = await PrivateBus.StartAsync();
        using var connection = new Tmds.DBus.Protocol.DBusConnection(bus.Address);
        await connection.ConnectAsync();
        var network = await NetworkStandIn.StartAsync(connection, bus.Address);
        // The search field and the twelve pages, then the list, the switch,
        // and Forget; in the question, Cancel, then Forget.
        using var comp = await HeadlessCompositor.StartAsync(program!, outputs: [output], script: $"""
            wait-windows 1 30000
            wait 3000
            {string.Join("\n", Enumerable.Repeat("key tab\nwait 100", 14))}
            key down
            wait 500
            {Shot("chosen")}
            key tab
            key space
            wait 800
            key tab
            wait 200
            {Shot("switched")}
            key enter
            wait 1000
            {Shot("question")}
            key tab
            wait 100
            key enter
            wait 1000
            {Shot("forgotten")}
            wait 60000
            """, settings: Settings);
        var (app, said) = Start(comp, ["--session-bus", "none", "--page", "network", "--theme", theme, "--language", language, "--power-bus", bus.Address],
            new Dictionary<string, string> { [Reika.UI.TextAudit.Variable] = "1" });
        try
        {
            await WaitFor(said, app, l => l == "page network: connect automatically off: Done");
            await WaitFor(said, app, l => l == "page network: forget: Done");
            await Task.Delay(2500, TestContext.Current.CancellationToken);
            Assert.Equal(2, network.Manager.SavedSettings().Length);
            // The connected one stays.
            Assert.Contains(network.Manager.SavedSettings(), s => s["connection"]["id"].GetString() == "Chiba-Net");
            lock (said)
            {
                Assert.DoesNotContain(said, l => l.StartsWith("text: cut ", StringComparison.Ordinal));
                if (language == "qps-ploc")
                    Assert.DoesNotContain(said, l => l.StartsWith("text: plain ", StringComparison.Ordinal));
                // Networks' names are only on the screen.
                Assert.DoesNotContain(said, l => l.Contains("Chiba-Net", StringComparison.Ordinal) && !l.StartsWith("text: ", StringComparison.Ordinal));
            }
        }
        finally
        {
            Stop(app);
        }
    }

    /// <summary>
    /// With the keyboard: Bluetooth is turned off, which asks because of the
    /// mouse and keyboard, and on; then a phone is found, and paired by
    /// comparing codes.
    /// </summary>
    [Theory]
    [InlineData("en-US", "night", "1280x800")]
    [InlineData("ja-JP", "smog", "1920x1200*1.5")]
    [InlineData("qps-ploc", "night", "1280x800")]
    public async Task BluetoothIsTurnedOffAndADevicePaired(string language, string theme, string output)
    {
        var program = HeadlessCompositor.Program;
        Assert.SkipWhen(program is null, "No reika-comp: set REIKA_COMP, or build the reika-comp checkout beside this one.");
        Assert.SkipWhen(PrivateBus.Daemon is null, "No dbus-daemon.");
        var shots = Environment.GetEnvironmentVariable("REIKA_SHOTS") is { Length: > 0 } keep ? keep : null;
        string Shot(string name) => shots is null ? "" : $"screenshot {Path.Combine(shots, $"bluetooth-{language}-{name}.png")}";
        static string Tab(int times, string key = "tab") => string.Join("\n", Enumerable.Repeat($"key {key}\nwait 100", times));
        await using var bus = await PrivateBus.StartAsync();
        using var connection = new Tmds.DBus.Protocol.DBusConnection(bus.Address);
        await connection.ConnectAsync();
        var bluez = await BluetoothStandIn.StartAsync(connection);
        // The search field and the twelve pages, then the switch, which
        // keeps the keyboard. From there Visible, two buttons for each of the
        // four devices, and Add a device: it goes, and the first device that
        // is found has the keyboard; the phone is the second.
        using var comp = await HeadlessCompositor.StartAsync(program!, outputs: [output], script: $"""
            wait-windows 1 30000
            wait 3000
            {Tab(14)}
            key space
            wait 800
            {Shot("question")}
            key tab
            wait 100
            key enter
            wait 1500
            {Shot("off")}
            key space
            wait 1500
            {Tab(10)}
            key enter
            wait 1200
            {Shot("found")}
            key tab
            wait 100
            key enter
            wait 1000
            {Shot("compare")}
            key enter
            wait 1200
            {Shot("paired")}
            wait 60000
            """, settings: Settings);
        var (app, said) = Start(comp, ["--session-bus", "none", "--page", "bluetooth", "--theme", theme, "--language", language, "--power-bus", bus.Address],
            new Dictionary<string, string> { [Reika.UI.TextAudit.Variable] = "1" });
        try
        {
            await WaitFor(said, app, l => l == "page bluetooth: pair: Done");
            Assert.Equal("yes", bluez.Answer);
            await Task.Delay(2500, TestContext.Current.CancellationToken);
            lock (said)
            {
                Assert.DoesNotContain(said, l => l.StartsWith("text: cut ", StringComparison.Ordinal));
                if (language == "qps-ploc")
                    Assert.DoesNotContain(said, l => l.StartsWith("text: plain ", StringComparison.Ordinal));
                // Names and codes are only on the screen.
                Assert.DoesNotContain(said, l => !l.StartsWith("text: ", StringComparison.Ordinal)
                    && (l.Contains("Case", StringComparison.Ordinal) || l.Contains("02_00", StringComparison.Ordinal) || l.Contains("000042", StringComparison.Ordinal)));
            }
        }
        finally
        {
            Stop(app);
        }
    }

    /// <summary>
    /// A click on Smog writes the compositor's file, which the compositor and
    /// the app follow at once: the screenshot after it shows both in Smog.
    /// </summary>
    [Fact]
    public async Task AClickChangesTheTheme()
    {
        var program = HeadlessCompositor.Program;
        Assert.SkipWhen(program is null, "No reika-comp: set REIKA_COMP, or build the reika-comp checkout beside this one.");
        var shots = Environment.GetEnvironmentVariable("REIKA_SHOTS") is { Length: > 0 } keep ? keep : null;
        // The window is centered: at 1280x800, its Smog button is here.
        using var comp = await HeadlessCompositor.StartAsync(program!, outputs: ["1280x800"], script: $"""
            wait-windows 1 30000
            wait 2500
            click 673 224
            wait 2000
            {(shots is null ? "" : $"screenshot {Path.Combine(shots, "appearance-clicked-smog.png")}")}
            wait 60000
            """);
        var (app, output) = Start(comp, ["--session-bus", "none", "--page", "appearance", "--language", "en-US"]);
        try
        {
            await WaitFor(output, app, l => l == "page appearance: theme smog");
            await WaitFor(output, app, l => l == "files: comp changed");
            // Until the screenshot after the click is taken.
            if (shots is not null)
                await Task.Delay(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken);
        }
        finally
        {
            Stop(app);
        }
    }

    /// <summary>
    /// Displays at 1920x1080 and 2560x1440: the app, maximized, sets the
    /// first to 150 % and applies it. The compositor keeps it when Enter
    /// chooses "Keep changes" (the focused answer), and puts 100 % back when
    /// the trial is left alone for 15 seconds, when the app is killed
    /// during it. <c>wlr-randr</c> reads the result, and still changes the
    /// layout afterward. (reika-comp's own tests end a trial by changing
    /// the monitors.)
    /// </summary>
    [Theory]
    [InlineData("keep")]
    [InlineData("expire")]
    [InlineData("kill")]
    public async Task ATrialIsKeptOrComesBack(string how)
    {
        var program = HeadlessCompositor.Program;
        Assert.SkipWhen(program is null, "No reika-comp: set REIKA_COMP, or build the reika-comp checkout beside this one.");
        Assert.SkipWhen(!File.Exists(WlrRandr), "No wlr-randr.");
        var then = how == "keep" ? "key return" : "";
        // Maximized at 1920x1080 in English: 150 % of the first display, then Apply.
        using var comp = await HeadlessCompositor.StartAsync(program!, outputs: ["1920x1080", "2560x1440"], script: $"""
            wait-windows 1 30000
            wait 2500
            button 0 maximize
            wait 1500
            click 536 604
            wait 800
            click 1852 1052
            wait 3000
            {then}
            wait 90000
            """, settings: Settings);
        var (app, output) = Start(comp, ["--session-bus", "none", "--page", "displays", "--language", "en-US"]);
        try
        {
            await WaitFor(output, app, l => l == "dialog KeepDialog");
            lock (output)
                Assert.Contains(output, l => l.StartsWith("displays: apply HEADLESS-1 1920x1080@60 1.5x at 0,0", StringComparison.Ordinal));
            Assert.Equal(1.5, await Scale(comp, "HEADLESS-1"));
            var started = Stopwatch.StartNew();
            switch (how)
            {
                case "keep":
                    await WaitFor(output, app, l => l == "displays: trial kept");
                    await WaitFor(output, app, l => l == "dialog closed");
                    break;
                case "expire":
                    await WaitFor(output, app, l => l == "displays: trial expired");
                    Assert.InRange(started.Elapsed.TotalSeconds, 9, 16);
                    break;
                case "kill":
                    app.Kill();
                    app.WaitForExit();
                    break;
            }
            var wanted = how == "keep" ? 1.5 : 1.0;
            while (await Scale(comp, "HEADLESS-1") != wanted)
            {
                Assert.True(started.Elapsed < TimeSpan.FromSeconds(30), $"HEADLESS-1 is not at {wanted}x.");
                await Task.Delay(500, TestContext.Current.CancellationToken);
            }
            if (how == "kill")
                Assert.InRange(started.Elapsed.TotalSeconds, 9, 20);
            if (how == "expire")
            {
                // Other programs arrange displays as before.
                Assert.Equal(0, await Run(comp, WlrRandr, "--output", "HEADLESS-2", "--scale", "2"));
                Assert.Equal(2.0, await Scale(comp, "HEADLESS-2"));
            }
        }
        finally
        {
            Stop(app);
        }
    }

    /// <summary>The shell: <c>REIKA_SHELL</c>, or the Release build in the <c>reika-shell</c> checkout beside this one.</summary>
    static string? ShellProgram
    {
        get
        {
            var siblings = typeof(WindowTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "Siblings").Value!;
            var path = Environment.GetEnvironmentVariable("REIKA_SHELL") is { Length: > 0 } shell ? shell
                : Path.Combine(siblings, "reika-shell", "src", "Reika.Shell", "bin", "Release", "net10.0", "reika-shell");
            return File.Exists(path) ? Path.GetFullPath(path) : null;
        }
    }

    /// <summary>
    /// The real shell shows the panel's preview: Top is shown, then
    /// discarded when the page is left; Right is applied. Then Left is
    /// previewed and the app killed: its next start puts Right back.
    /// Screenshots of each step with <c>REIKA_SHOTS</c>.
    /// </summary>
    [Fact]
    public async Task ThePanelIsPreviewedDiscardedAndApplied()
    {
        var program = HeadlessCompositor.Program;
        Assert.SkipWhen(program is null, "No reika-comp: set REIKA_COMP, or build the reika-comp checkout beside this one.");
        var shellProgram = ShellProgram;
        Assert.SkipWhen(shellProgram is null, "No reika-shell: set REIKA_SHELL, or build the reika-shell checkout beside this one.");
        var shots = Environment.GetEnvironmentVariable("REIKA_SHOTS") is { Length: > 0 } keep ? keep : null;
        string Shot(string name) => shots is null ? "" : $"screenshot {Path.Combine(shots, $"panel-preview-{name}.png")}";
        // The window at 1280x800, in English: Top, Appearance's row, the dialog's Discard,
        // the page's row, Right, Apply, Left.
        using var comp = await HeadlessCompositor.StartAsync(program!, outputs: ["1280x800"], script: $"""
            wait-windows 1 30000
            wait 3000
            click 613 202
            wait 2000
            {Shot("top")}
            wait 500
            click 269 172
            wait 1500
            {Shot("dialog")}
            wait 500
            click 706 439
            wait 2000
            {Shot("discarded")}
            wait 500
            click 280 206
            wait 1000
            click 775 202
            wait 1500
            click 1023 686
            wait 2000
            {Shot("applied")}
            wait 500
            click 725 202
            wait 120000
            """, settings: $"[privileged]\n\"{shellProgram}\" = [\"windows\"]\n");
        var root = (string)typeof(HeadlessCompositor).GetField("_root", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(comp)!;
        var file = Path.Combine(root, "config", "reika", "shell", "shell.toml");
        var copy = Path.Combine(root, "state", "reika", "settings", "shell-shell.toml");
        // The test machine's own Desktop folder stays out of the screenshots.
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "version = 1\n[desktop]\nicons = false\n");

        var (shell, shellOutput) = Start(comp, shellProgram!, ["--no-tray", "--no-notifications", "--no-polkit", "--no-power-key", "--no-audio",
            "--no-theme-export", "--language", "en-US"]);
        (Process Process, List<string> Output)? app = null;
        try
        {
            await WaitFor(shellOutput, shell, l => l.StartsWith("shell: window list", StringComparison.Ordinal));
            app = Start(comp, App, ["--session-bus", "none", "--page", "panel", "--language", "en-US"]);
            var (process, output) = app.Value;
            await WaitFor(output, process, l => l == "page panel: preview edge top");
            Assert.True(File.Exists(copy));
            await WaitFor(shellOutput, shell, l => l == "settings: changed");
            await WaitFor(output, process, l => l == "dialog LeaveDialog");
            await WaitFor(output, process, l => l == "page panel: discarded");
            await WaitFor(output, process, l => l == "page appearance");
            Assert.Equal("version = 1\n[desktop]\nicons = false\n\n[panel]\n", File.ReadAllText(file));
            await WaitFor(output, process, l => l == "page panel: applied");
            Assert.Contains("edge = \"right\"", File.ReadAllText(file), StringComparison.Ordinal);
            Assert.False(File.Exists(copy));
            lock (shellOutput)
                Assert.True(shellOutput.Count(l => l == "settings: changed") >= 3, string.Join('\n', shellOutput));

            // Left, then the app is gone: its next start puts Right back.
            await WaitFor(output, process, l => l == "page panel: preview edge left");
            Stop(process);
            Assert.True(File.Exists(copy));
            app = Start(comp, App, ["--session-bus", "none", "--page", "panel", "--language", "en-US"]);
            await WaitFor(app.Value.Output, app.Value.Process, l => l == "page panel: put back a preview left by an earlier run");
            Assert.Contains("edge = \"right\"", File.ReadAllText(file), StringComparison.Ordinal);
            Assert.False(File.Exists(copy));
        }
        finally
        {
            if (app is { } running)
                Stop(running.Process);
            Stop(shell);
        }
    }

    const string WlrRandr = "/usr/bin/wlr-randr";

    /// <summary>A display's scale, as wlr-randr reads it.</summary>
    static async Task<double> Scale(HeadlessCompositor comp, string name)
    {
        var (code, text) = await RunText(comp, WlrRandr);
        Assert.Equal(0, code);
        var block = text.Split('\n').SkipWhile(l => !l.StartsWith(name + " ", StringComparison.Ordinal)).Skip(1)
            .TakeWhile(l => l.StartsWith(' '));
        var line = block.First(l => l.Trim().StartsWith("Scale:", StringComparison.Ordinal));
        return double.Parse(line.Trim()["Scale:".Length..], System.Globalization.CultureInfo.InvariantCulture);
    }

    static async Task<int> Run(HeadlessCompositor comp, string program, params string[] args) => (await RunText(comp, program, args)).Code;

    static async Task<(int Code, string Text)> RunText(HeadlessCompositor comp, string program, params string[] args)
    {
        using var process = comp.Start(program, args);
        var text = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        return (process.ExitCode, await text + await errors);
    }

    [Fact]
    public async Task ASecondStartOpensItsPageInTheFirst()
    {
        var program = HeadlessCompositor.Program;
        Assert.SkipWhen(program is null, "No reika-comp: set REIKA_COMP, or build the reika-comp checkout beside this one.");
        Assert.SkipWhen(PrivateBus.Daemon is null, "No dbus-daemon.");
        Assert.SkipWhen(!CoreLimit.AllowsOne(), CoreLimit.Reason);
        await using var bus = await PrivateBus.StartAsync();
        using var comp = await HeadlessCompositor.StartAsync(program!, outputs: ["1280x800"], script: "wait 120000\n");
        var (first, firstOutput) = Start(comp, ["--session-bus", bus.Address, "--language", "en-US"]);
        try
        {
            await WaitFor(firstOutput, first, l => l == "bus: org.reika.Settings");
            var (second, secondOutput) = Start(comp, ["--session-bus", bus.Address, "--page", "appearance"]);
            try
            {
                Assert.True(second.WaitForExit(TimeSpan.FromSeconds(30)), "The second start did not end.");
                second.WaitForExit();
                Assert.Equal(0, second.ExitCode);
                lock (secondOutput)
                    Assert.Contains("opened appearance in the running app", secondOutput);
            }
            finally
            {
                Stop(second);
            }
            await WaitFor(firstOutput, first, l => l == "open appearance");
        }
        finally
        {
            Stop(first);
        }
    }

    static (Process Process, List<string> Output) Start(HeadlessCompositor comp, string[] args, IReadOnlyDictionary<string, string>? environment = null)
        => Start(comp, App, args, environment);

    /// <summary>A laptop's power services: a battery with a charge limit, a lid, and the three profiles.</summary>
    static async Task<Tmds.DBus.Protocol.DBusConnection> Laptop(string address)
    {
        var connection = new Tmds.DBus.Protocol.DBusConnection(address);
        await connection.ConnectAsync();
        var upower = new UPowerStandIn(connection) { LidIsPresent = true };
        upower.Add("DisplayDevice", new DeviceValues { Type = 2, IsPresent = true, Percentage = 70, State = 2 });
        upower.Add("battery_BAT0", new DeviceValues
        {
            Type = 2,
            IsPresent = true,
            PowerSupply = true,
            Percentage = 70,
            State = 2,
            ChargeThresholdSupported = true,
            ChargeStartThreshold = 75,
            ChargeEndThreshold = 80,
        });
        connection.AddMethodHandler(new ProfilesStandIn(connection));
        await connection.RequestNameAsync("org.freedesktop.UPower");
        await connection.RequestNameAsync("net.hadess.PowerProfiles");
        return connection;
    }

    /// <summary>What a page needs of the system.</summary>
    static async Task<Tmds.DBus.Protocol.DBusConnection> StandIns(string page, string address)
    {
        if (page == "power")
            return await Laptop(address);
        if (page == "datetime")
            return (await Clock(address)).Connection;
        var connection = new Tmds.DBus.Protocol.DBusConnection(address);
        await connection.ConnectAsync();
        if (page == "users")
        {
            var accounts = new AccountStandIn(connection);
            accounts.Users.Add(You("Case Operator"));
            accounts.Users.Add(new StandInUser { Uid = 60001, Login = "molly", Name = "Molly Millions", Type = 1 });
            accounts.Users.Add(new StandInUser { Uid = 60002, Login = "dixie", Name = "Dixie Flatline", Locked = true });
            connection.AddMethodHandler(accounts);
            await connection.RequestNameAsync(AccountStandIn.Name);
            var reader = new FingerprintStandIn(connection) { Statuses = ["enroll-stage-passed"] };
            reader.Knows("left-thumb");
            reader.Knows("right-index-finger");
            connection.AddMethodHandler(reader);
            await connection.RequestNameAsync(FingerprintStandIn.Name);
        }
        else if (page == "bluetooth")
            await BluetoothStandIn.StartAsync(connection);
        else
            await NetworkStandIn.StartAsync(connection, address);
        return connection;
    }

    /// <summary>The user of the tests, with a made-up name.</summary>
    static StandInUser You(string name) =>
        new() { Uid = uint.Parse(File.ReadLines("/proc/self/status").First(l => l.StartsWith("Uid:", StringComparison.Ordinal)).Split('\t')[1], System.Globalization.CultureInfo.InvariantCulture), Login = "operator", Name = name, Type = 1 };

    /// <summary>A computer's time settings.</summary>
    static async Task<(Tmds.DBus.Protocol.DBusConnection Connection, TimeStandIn Time)> Clock(string address)
    {
        var connection = new Tmds.DBus.Protocol.DBusConnection(address);
        await connection.ConnectAsync();
        return (connection, await ClockStandIn.StartAsync(connection));
    }

    static (Process Process, List<string> Output) Start(HeadlessCompositor comp, string program, string[] args, IReadOnlyDictionary<string, string>? environment = null)
    {
        var output = new List<string>();
        // The app never reaches the session's audio server or the system bus.
        if (program == App && !args.Contains("--audio-server"))
            args = [.. args, "--audio-server", "none"];
        if (program == App && !args.Contains("--power-bus"))
            args = [.. args, "--power-bus", "none"];
        var process = comp.Start(program, args, environment);
        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is { } line)
                lock (output)
                    output.Add(line);
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is { } line)
                lock (output)
                    output.Add("stderr: " + line);
        };
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        return (process, output);
    }

    static void Stop(Process process)
    {
        try
        {
            _ = process.HasExited;
        }
        catch (InvalidOperationException)
        {
            // Stopped already.
            return;
        }
        if (!process.HasExited)
            process.Kill();
        process.WaitForExit();
        process.Dispose();
    }

    static async Task WaitFor(List<string> output, Process process, Func<string, bool> match)
    {
        var deadline = Stopwatch.StartNew();
        while (true)
        {
            lock (output)
            {
                if (output.Any(match))
                    return;
            }
            if (process.HasExited || deadline.Elapsed > Patience)
            {
                lock (output)
                    Assert.Fail($"Not seen. The app said:\n{string.Join('\n', output)}");
            }
            await Task.Delay(100, TestContext.Current.CancellationToken);
        }
    }
}
