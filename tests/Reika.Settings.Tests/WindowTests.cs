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
    };

    /// <summary>The page, and for a page taller than the window, the window maximized.</summary>
    [Theory]
    [MemberData(nameof(Looks))]
    public async Task TheWindowOpensOnItsPage(string page, string theme, string language, string output)
    {
        var program = HeadlessCompositor.Program;
        Assert.SkipWhen(program is null, "No reika-comp: set REIKA_COMP, or build the reika-comp checkout beside this one.");
        var shots = Environment.GetEnvironmentVariable("REIKA_SHOTS") is { Length: > 0 } keep ? keep : null;
        var name = $"{page}-{theme}-{language}-{output.Replace('*', '@')}";
        var shot = shots is null ? "" : $"screenshot {Path.Combine(shots, $"{name}.png")}";
        var maximized = shots is null || page != "input" ? "" : $"""
            button 0 maximize
            wait 1500
            screenshot {Path.Combine(shots, $"{name}-maximized.png")}
            {(output == "1920x1200" ? $"click 540 159\nwait 1000\nscreenshot {Path.Combine(shots, $"{name}-picker.png")}" : "")}
            """;
        using var comp = await HeadlessCompositor.StartAsync(program!, outputs: [output], script: $"""
            wait-windows 1 30000
            wait 2500
            {shot}
            {maximized}
            wait 60000
            """);
        var (app, output_) = Start(comp, ["--session-bus", "none", "--page", page, "--theme", theme, "--language", language]);
        try
        {
            await WaitFor(output_, app, l => l == $"page {page}");
            await Task.Delay(TimeSpan.FromSeconds(maximized.Length > 0 ? 8 : 4), TestContext.Current.CancellationToken);
            Assert.False(app.HasExited, string.Join('\n', output_));
            lock (output_)
                Assert.DoesNotContain(output_, l => l.StartsWith("stderr: ", StringComparison.Ordinal) || l.StartsWith("mistake: ", StringComparison.Ordinal)
                    || l.StartsWith("xkb: ", StringComparison.Ordinal));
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
            click 673 244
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

    [Fact]
    public async Task ASecondStartOpensItsPageInTheFirst()
    {
        var program = HeadlessCompositor.Program;
        Assert.SkipWhen(program is null, "No reika-comp: set REIKA_COMP, or build the reika-comp checkout beside this one.");
        Assert.SkipWhen(PrivateBus.Daemon is null, "No dbus-daemon.");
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

    static (Process Process, List<string> Output) Start(HeadlessCompositor comp, string[] args)
    {
        var output = new List<string>();
        var process = comp.Start(App, args);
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
