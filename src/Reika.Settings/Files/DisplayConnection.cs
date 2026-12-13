// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using NWayland;
using NWayland.Interop;
using NWayland.Protocols.Wayland;
using Reika.Protocols.ReikaDisplaysV1;
using Reika.Protocols.Wlr.WlrOutputManagementUnstableV1;
using Reika.Shell.Surfaces;

namespace Reika.Settings.Files;

/// <summary>How an apply went: the compositor uses the layout, refused it, or saw the monitors change first.</summary>
enum ApplyOutcome
{
    Trial,
    Failed,
    Cancelled,
}

/// <summary>How a trial ended: kept (saved), or the layout from before is back, and why.</summary>
enum TrialOutcome
{
    Kept,
    Reverted,
    Expired,
    MonitorsChanged,
    Failed,
}

/// <summary>
/// The compositor's displays, and trials of new layouts. Events come on any
/// thread.
/// </summary>
interface IDisplayService : IDisposable
{
    /// <summary>The displays, sorted by name, each time anything about them changes.</summary>
    event Action<IReadOnlyList<Display>>? Changed;

    /// <summary>How an apply went.</summary>
    event Action<ApplyOutcome>? Applied;

    /// <summary>How the trial ended.</summary>
    event Action<TrialOutcome>? TrialEnded;

    /// <summary>The compositor lets this program arrange displays.</summary>
    bool Available { get; }

    /// <summary>The last list, empty before the first.</summary>
    IReadOnlyList<Display> Current { get; }

    /// <summary>Applies a layout as a trial: the compositor puts the one from before back unless it is kept in time.</summary>
    void Apply(IReadOnlyList<Display> layout, int seconds);

    void Keep();

    void Revert();
}

/// <summary>
/// <c>wlr-output-management-v1</c> and Reika's <c>reika_displays_v1</c> on a
/// connection of the app's own. Each list is complete: the heads, their
/// modes, and their extras, as of the manager's <c>done</c>.
/// </summary>
sealed class DisplayConnection : WaylandLoop, IDisplayService
{
    ZwlrOutputManagerV1? _manager;
    ReikaDisplaysManagerV1? _extras;
    uint _serial;
    readonly List<Head> _heads = [];
    ReikaDisplayTrialV1? _trial;
    volatile IReadOnlyList<Display> _current = [];

    DisplayConnection(WlDisplay display) : base(display, "Reika displays")
    {
    }

    public event Action<IReadOnlyList<Display>>? Changed;

    public event Action<ApplyOutcome>? Applied;

    public event Action<TrialOutcome>? TrialEnded;

    public bool Available => _manager is not null && _extras is not null;

    public IReadOnlyList<Display> Current => _current;

    /// <summary>Connects to the compositor the app uses, and starts listening; null without a Wayland connection.</summary>
    public static DisplayConnection? Connect()
    {
        try
        {
            var connection = new DisplayConnection(ConnectDisplay(null));
            connection.Start();
            return connection;
        }
        catch (Exception e) when (e is NWaylandException or InvalidOperationException)
        {
            Log.Write($"displays: no connection: {e.Message}");
            return null;
        }
    }

    protected override void Global(WlRegistry registry, uint name, string @interface, uint version)
    {
        if (@interface == "zwlr_output_manager_v1" && version >= 4)
            _manager = ZwlrOutputManagerV1.Bind(registry, name, 4, new ManagerListener(this));
        else if (@interface == "reika_displays_manager_v1")
            _extras = ReikaDisplaysManagerV1.Bind(registry, name, 1);
    }

    protected override void GlobalRemove(WlRegistry registry, uint name)
    {
    }

    protected override void Ready()
    {
        Log.Write(Available ? "displays: ready" : "displays: the compositor does not let this program arrange displays");
        // Heads announced before the extension was bound get their extras now.
        foreach (var head in _heads.Where(h => h.Extras is null && _extras is not null))
            head.Extras = _extras!.GetHead(head.Proxy, new ExtrasListener(this, head));
        Publish();
    }

    protected override void Release()
    {
        _trial?.Dispose();
        foreach (var head in _heads)
        {
            head.Extras?.Dispose();
            foreach (var mode in head.Modes)
                mode.Proxy.Dispose();
            head.Proxy.Dispose();
        }
        _extras?.Dispose();
        _manager?.Dispose();
    }

    void Publish()
    {
        if (!IsReady)
            return;
        var list = _heads.Where(h => !h.Finished && h.Name is not null).Select(h => h.Snapshot())
            .OrderBy(d => d.Name, StringComparer.Ordinal).ToList();
        _current = list;
        Changed?.Invoke(list);
    }

    public void Apply(IReadOnlyList<Display> layout, int seconds) => Post(() =>
    {
        if (_manager is null || _extras is null)
        {
            Applied?.Invoke(ApplyOutcome.Failed);
            return;
        }
        var configuration = _manager.CreateConfiguration(_serial, new ConfigurationListener(this));
        var more = _extras.GetConfiguration(configuration);
        var current = _current;
        foreach (var head in _heads.Where(h => !h.Finished && h.Name is not null))
        {
            var wanted = layout.FirstOrDefault(d => d.Name == head.Name);
            var now = current.FirstOrDefault(d => d.Name == head.Name);
            if (wanted is null || !wanted.Enabled)
            {
                configuration.DisableHead(head.Proxy);
                continue;
            }
            var set = configuration.EnableHead(head.Proxy);
            if (wanted.Mode is { } mode && head.Modes.FirstOrDefault(m => !m.Finished && m.Mode is { } hm && hm.SameAs(mode)) is { } proxy)
                set.SetMode(proxy.Proxy);
            set.SetPosition(wanted.X, wanted.Y);
            set.SetScale(new WlFixed(wanted.Scale));
            if (now is null || now.Vrr != wanted.Vrr)
                more.SetVrrPolicy(head.Proxy, wanted.Vrr switch
                {
                    VrrPolicy.On => ReikaDisplayHeadV1.VrrPolicyEnum.On,
                    VrrPolicy.Fullscreen => ReikaDisplayHeadV1.VrrPolicyEnum.Fullscreen,
                    _ => ReikaDisplayHeadV1.VrrPolicyEnum.Off,
                });
            if (now is null || now.BitDepth != wanted.BitDepth)
                more.SetBitDepth(head.Proxy, (uint)wanted.BitDepth);
            if (wanted.Primary && now is { Primary: false })
                more.SetPrimary(head.Proxy);
            set.Dispose();
        }
        _trial?.Dispose();
        _trial = more.Trial((uint)seconds, new TrialListener(this));
        configuration.Apply();
        more.Dispose();
        Log.Write($"displays: apply {string.Join(", ", layout.Select(Describe))}");
    });

    static string Describe(Display d) => d.Enabled
        ? $"{d.Name} {d.Mode?.Width}x{d.Mode?.Height}@{d.Mode?.Hertz:0.###} {d.Scale:0.###}x at {d.X},{d.Y} vrr {d.Vrr.ToString().ToLowerInvariant()} {d.BitDepth} bits{(d.Primary ? " primary" : "")}"
        : $"{d.Name} off";

    public void Keep() => Post(() => _trial?.Keep());

    public void Revert() => Post(() => _trial?.Revert());

    /// <summary>A head and what it said, until the next <c>done</c>.</summary>
    sealed class Head(ZwlrOutputHeadV1 proxy)
    {
        public ZwlrOutputHeadV1 Proxy { get; } = proxy;
        public ReikaDisplayHeadV1? Extras { get; set; }
        public List<ModeEntry> Modes { get; } = [];
        public string? Name { get; set; }
        public string Make { get; set; } = "";
        public string Model { get; set; } = "";
        public string Serial { get; set; } = "";
        public (int, int) SizeMm { get; set; }
        public bool Enabled { get; set; }
        public ZwlrOutputModeV1? CurrentMode { get; set; }
        public (int X, int Y) Position { get; set; }
        public double Scale { get; set; } = 1;
        public bool Vrr { get; set; }
        public VrrPolicy? Policy { get; set; }
        public bool VrrCapable { get; set; }
        public int BitDepth { get; set; } = 8;
        public bool Primary { get; set; }
        public DisplaySetting Fixed { get; set; }
        public bool Finished { get; set; }

        public Display Snapshot()
        {
            var modes = Modes.Where(m => !m.Finished && m.Mode is not null).Select(m => m.Mode!).ToList();
            var current = Modes.FirstOrDefault(m => m.Proxy == CurrentMode && !m.Finished)?.Mode;
            return new Display
            {
                Name = Name!,
                Make = Make,
                Model = Model,
                Serial = Serial,
                WidthMm = SizeMm.Item1,
                HeightMm = SizeMm.Item2,
                Modes = modes,
                Enabled = Enabled,
                Mode = Enabled ? current : null,
                X = Position.X,
                Y = Position.Y,
                Scale = Scale,
                Vrr = Policy ?? (Vrr ? VrrPolicy.On : VrrPolicy.Off),
                VrrCapable = VrrCapable,
                BitDepth = BitDepth,
                Primary = Enabled && Primary,
                Fixed = Fixed,
            };
        }
    }

    sealed class ModeEntry(ZwlrOutputModeV1 proxy)
    {
        public ZwlrOutputModeV1 Proxy { get; } = proxy;
        public (int W, int H) Size { get; set; }
        public int Refresh { get; set; }
        public bool Preferred { get; set; }
        public bool Finished { get; set; }
        public DisplayMode? Mode => Size.W > 0 ? new DisplayMode(Size.W, Size.H, Refresh, Preferred) : null;
    }

    sealed class ManagerListener(DisplayConnection c) : ZwlrOutputManagerV1.Listener
    {
        protected override void Head(ZwlrOutputManagerV1 eventSender, NewId<ZwlrOutputHeadV1, ZwlrOutputHeadV1.Listener> head)
        {
            Head? entry = null;
            var listener = new HeadListener(c, () => entry!);
            entry = new Head(head.GetAndConsume(listener));
            if (c._extras is not null)
                entry.Extras = c._extras.GetHead(entry.Proxy, new ExtrasListener(c, entry));
            c._heads.Add(entry);
        }

        protected override void Done(ZwlrOutputManagerV1 eventSender, uint serial)
        {
            c._serial = serial;
            c.Publish();
        }

        protected override void Finished(ZwlrOutputManagerV1 eventSender)
        {
            c._manager = null;
            c.Publish();
        }
    }

    sealed class HeadListener(DisplayConnection c, Func<Head> head) : ZwlrOutputHeadV1.Listener
    {
        protected override void Name(ZwlrOutputHeadV1 eventSender, string name) => head().Name = name;

        protected override void PhysicalSize(ZwlrOutputHeadV1 eventSender, int width, int height) => head().SizeMm = (width, height);

        protected override void Mode(ZwlrOutputHeadV1 eventSender, NewId<ZwlrOutputModeV1, ZwlrOutputModeV1.Listener> mode)
        {
            ModeEntry? entry = null;
            entry = new ModeEntry(mode.GetAndConsume(new ModeListener(() => entry!)));
            head().Modes.Add(entry);
        }

        protected override void Enabled(ZwlrOutputHeadV1 eventSender, int enabled) => head().Enabled = enabled != 0;

        protected override void CurrentMode(ZwlrOutputHeadV1 eventSender, ZwlrOutputModeV1? mode) => head().CurrentMode = mode;

        protected override void Position(ZwlrOutputHeadV1 eventSender, int x, int y) => head().Position = (x, y);

        protected override void Scale(ZwlrOutputHeadV1 eventSender, WlFixed scale) => head().Scale = DisplayLayout.RoundScale((double)scale);

        protected override void Finished(ZwlrOutputHeadV1 eventSender)
        {
            var h = head();
            h.Finished = true;
            c._heads.Remove(h);
            h.Extras?.Dispose();
            foreach (var mode in h.Modes)
                mode.Proxy.Dispose();
            h.Proxy.Dispose();
        }

        protected override void Make(ZwlrOutputHeadV1 eventSender, string make) => head().Make = make;

        protected override void Model(ZwlrOutputHeadV1 eventSender, string model) => head().Model = model;

        protected override void SerialNumber(ZwlrOutputHeadV1 eventSender, string serialNumber) => head().Serial = serialNumber;

        protected override void AdaptiveSync(ZwlrOutputHeadV1 eventSender, ZwlrOutputHeadV1.AdaptiveSyncStateEnum state) =>
            head().Vrr = state == ZwlrOutputHeadV1.AdaptiveSyncStateEnum.Enabled;
    }

    sealed class ModeListener(Func<ModeEntry> mode) : ZwlrOutputModeV1.Listener
    {
        protected override void Size(ZwlrOutputModeV1 eventSender, int width, int height) => mode().Size = (width, height);

        protected override void Refresh(ZwlrOutputModeV1 eventSender, int refresh) => mode().Refresh = refresh;

        protected override void Preferred(ZwlrOutputModeV1 eventSender) => mode().Preferred = true;

        protected override void Finished(ZwlrOutputModeV1 eventSender)
        {
            var m = mode();
            m.Finished = true;
            m.Proxy.Dispose();
        }
    }

    sealed class ExtrasListener(DisplayConnection c, Head head) : ReikaDisplayHeadV1.Listener
    {
        protected override void Primary(ReikaDisplayHeadV1 eventSender, uint primary) => head.Primary = primary != 0;

        protected override void VrrPolicy(ReikaDisplayHeadV1 eventSender, ReikaDisplayHeadV1.VrrPolicyEnum policy) =>
            head.Policy = policy switch
            {
                ReikaDisplayHeadV1.VrrPolicyEnum.On => Files.VrrPolicy.On,
                ReikaDisplayHeadV1.VrrPolicyEnum.Fullscreen => Files.VrrPolicy.Fullscreen,
                _ => Files.VrrPolicy.Off,
            };

        protected override void BitDepth(ReikaDisplayHeadV1 eventSender, uint bits) => head.BitDepth = (int)bits;

        protected override void Capabilities(ReikaDisplayHeadV1 eventSender, ReikaDisplayHeadV1.CapabilityEnum capabilities) =>
            head.VrrCapable = capabilities.HasFlag(ReikaDisplayHeadV1.CapabilityEnum.Vrr);

        protected override void Fixed(ReikaDisplayHeadV1 eventSender, ReikaDisplayHeadV1.SettingEnum settings) =>
            head.Fixed = (DisplaySetting)(int)settings;

        // The extras of a round come with the manager's done; one sent alone
        // (a new primary screen, say) is published here.
        protected override void Done(ReikaDisplayHeadV1 eventSender) => c.Publish();
    }

    sealed class ConfigurationListener(DisplayConnection c) : ZwlrOutputConfigurationV1.Listener
    {
        protected override void Succeeded(ZwlrOutputConfigurationV1 eventSender) => End(eventSender, ApplyOutcome.Trial);

        protected override void Failed(ZwlrOutputConfigurationV1 eventSender) => End(eventSender, ApplyOutcome.Failed);

        protected override void Cancelled(ZwlrOutputConfigurationV1 eventSender) => End(eventSender, ApplyOutcome.Cancelled);

        void End(ZwlrOutputConfigurationV1 configuration, ApplyOutcome outcome)
        {
            configuration.Dispose();
            Log.Write($"displays: {outcome.ToString().ToLowerInvariant()}");
            c.Applied?.Invoke(outcome);
        }
    }

    sealed class TrialListener(DisplayConnection c) : ReikaDisplayTrialV1.Listener
    {
        protected override void Kept(ReikaDisplayTrialV1 eventSender) => End(eventSender, TrialOutcome.Kept);

        protected override void Reverted(ReikaDisplayTrialV1 eventSender, ReikaDisplayTrialV1.ReasonEnum reason) =>
            End(eventSender, reason switch
            {
                ReikaDisplayTrialV1.ReasonEnum.Expired => TrialOutcome.Expired,
                ReikaDisplayTrialV1.ReasonEnum.Monitors => TrialOutcome.MonitorsChanged,
                ReikaDisplayTrialV1.ReasonEnum.Failed => TrialOutcome.Failed,
                // Not applied: the configuration's answer says so already.
                ReikaDisplayTrialV1.ReasonEnum.NotApplied => (TrialOutcome)(-1),
                _ => TrialOutcome.Reverted,
            });

        void End(ReikaDisplayTrialV1 trial, TrialOutcome outcome)
        {
            if (c._trial == trial)
                c._trial = null;
            trial.Dispose();
            if ((int)outcome < 0)
                return;
            Log.Write($"displays: trial {outcome.ToString().ToLowerInvariant()}");
            c.TrialEnded?.Invoke(outcome);
        }
    }
}
