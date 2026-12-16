// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.UI;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Reika.Services.Audio;
using Reika.Settings.Files;
using Reika.UI.Controls;
using L = Reika.Localization.Localization;

namespace Reika.Settings.Pages;

/// <summary>
/// Sound: the output (the default one, as the volume applet sets it), its
/// volume and balance; the microphone, its volume, and a meter of what it
/// hears while the page is shown. These are the audio server's, through
/// libpulse (PipeWire's <c>pipewire-pulse</c>), not a file's. The guide's
/// alert sounds and volume step wait for their features (M6, "Left out of
/// M6").
/// </summary>
sealed class SoundPage(SettingsContext context) : SettingsPage(context)
{
    public override string Id => "sound";
    public override PageGroup Group => PageGroup.Hardware;
    public override string Glyph => "volume";
    public override string Title => Strings.PageSound;
    public override IReadOnlyList<SettingsSource> Sources => [];

    /// <summary>How long a slider rests before its level is set: short, so it is heard while dragging.</summary>
    static readonly TimeSpan Rest = TimeSpan.FromMilliseconds(60);

    /// <summary>The meter's ticks, as the volume OSD's.</summary>
    const int Ticks = 20;

    /// <summary>The quietest level the meter shows, in decibels below full scale.</summary>
    const double Floor = 60;

    AudioMixer? _mixer;
    AudioMeter? _meter;
    bool _shown;
    TextBlock _absent = null!;
    StackPanel _sections = null!;
    StackPanel _outputs = null!;
    SliderField _volume = null!;
    SliderField _balance = null!;
    Grid _balanceField = null!;
    ComboBox _input = null!;
    SliderField _inputVolume = null!;
    StackPanel _ticks = null!;
    Control? _footer;
    double _peak;
    bool _refreshing;

    /// <summary>A note instead of Defaults: nothing here is in a file.</summary>
    public override Control Footer => _footer ??= Ui.Text(() => Strings.SettingsRightAway, "muted");

    AudioState State => _mixer?.State ?? AudioState.None;

    AudioDevice? Output => State.Outputs.FirstOrDefault(d => d.Name == State.DefaultOutput);

    AudioDevice? Input => State.Inputs.FirstOrDefault(d => d.Name == State.DefaultInput);

    protected override Control Build()
    {
        _mixer = Context.Audio();
        _mixer.StateChanged += (_, _) => Refresh();
        _mixer.Diagnostic += (_, what) => Log.Write($"page sound: {what}");
        if (!_mixer.Start())
            Log.Write("page sound: no libpulse");

        _absent = Ui.Text(() => Strings.SoundNoServer, "muted");
        _absent.Name = "NoAudio";

        _outputs = new StackPanel { Name = "Outputs", Spacing = 2 };
        AutomationProperties.SetName(_outputs, Strings.SoundOutputDevice);
        _volume = new SliderField("Volume", 0, 100, 1, v => Strings.SoundPercent((long)Math.Round(v)),
            v => Set(Output, (mixer, device) => mixer.SetVolume(device, (int)Math.Round(v)), $"volume {v:0}"), Rest);
        _balance = new SliderField("Balance", -100, 100, 5, Balance,
            v => Set(Output, (mixer, device) => mixer.SetBalance(device, (int)Math.Round(v)), $"balance {v:0}"), Rest);
        _balanceField = Ui.Field(() => Strings.SoundBalance, _balance.View);

        // Devices go by their own names.
        _input = new ComboBox { Name = "Microphone", MinWidth = 280 }.AsData();
        _input.SelectionChanged += (_, _) =>
        {
            if (_refreshing || _input.SelectedItem is not ComboBoxItem { Tag: string name }
                || State.Inputs.FirstOrDefault(d => d.Name == name) is not { } device || name == State.DefaultInput)
                return;
            Set(device, (mixer, d) => mixer.SetDefault(d), $"microphone {name}");
        };
        _inputVolume = new SliderField("InputVolume", 0, 100, 1, v => Strings.SoundPercent((long)Math.Round(v)),
            v => Set(Input, (mixer, device) => mixer.SetVolume(device, (int)Math.Round(v)), $"input volume {v:0}"), Rest);
        _ticks = new StackPanel { Name = "Level", Orientation = Orientation.Horizontal, Spacing = 3, Height = 12 };
        for (var i = 0; i < Ticks; i++)
            _ticks.Children.Add(new Border { Width = 8, Height = 12 });
        _ticks.ActualThemeVariantChanged += (_, _) => ShowLevel(_peak);

        _sections = new StackPanel
        {
            Children =
            {
                Ui.Section(() => Strings.SoundOutputSection,
                    Setting(() => Strings.SoundOutputDevice, Ui.Field(() => Strings.SoundOutputDevice, _outputs)),
                    Setting(() => Strings.SoundVolume, Ui.Field(() => Strings.SoundVolume, _volume.View)),
                    Setting(() => Strings.SoundBalance, _balanceField)),
                Ui.Section(() => Strings.SoundInputSection,
                    Setting(() => Strings.SoundMicrophone, Ui.Field(() => Strings.SoundMicrophone, _input)),
                    Setting(() => Strings.SoundInputVolume, Ui.Field(() => Strings.SoundInputVolume, _inputVolume.View)),
                    Setting(() => Strings.SoundLevel, Ui.Field(() => Strings.SoundLevel, _ticks, () => Strings.SoundLevelHint))),
            },
        };
        var view = new StackPanel { Children = { _absent, _sections } };
        // The microphone is heard only while the page is on screen.
        view.AttachedToVisualTree += (_, _) =>
        {
            _shown = true;
            Listen();
        };
        view.DetachedFromVisualTree += (_, _) =>
        {
            _shown = false;
            Listen();
        };
        return view;
    }

    static string Balance(double value)
    {
        var amount = (long)Math.Round(Math.Abs(value));
        return amount == 0 ? Strings.SoundCenter : value < 0 ? Strings.SoundLeft(amount) : Strings.SoundRight(amount);
    }

    void Set(AudioDevice? device, Action<AudioMixer, AudioDevice> set, string what)
    {
        if (_mixer is null || device is null)
            return;
        set(_mixer, device);
        Log.Write($"page sound: {what}");
    }

    public override void Refresh()
    {
        if (_mixer is null)
            return;
        _refreshing = true;
        try
        {
            var connected = _mixer.Connected;
            _absent.IsVisible = !connected;
            _sections.IsVisible = connected;

            ShowOutputs();
            var output = Output;
            _volume.Show(output?.Volume ?? 0, output is not null);
            _balanceField.IsVisible = output?.Balance is not null;
            _balance.Show(output?.Balance ?? 0, output?.Balance is not null);

            List<ComboBoxItem> items = [.. State.Inputs.Select(d => new ComboBoxItem { Content = Label(d), Tag = d.Name })];
            if (items.Count == 0)
                items.Add(new ComboBoxItem { Content = Strings.SoundNoMicrophone, Tag = "" });
            Ui.Choices(_input, items, Input?.Name ?? "");
            _input.IsEnabled = State.Inputs.Count > 1;
            var input = Input;
            _inputVolume.Show(input?.Volume ?? 0, input is not null);
        }
        finally
        {
            _refreshing = false;
        }
        Listen();
    }

    static string Label(AudioDevice device) => device.Port.Length > 0 ? $"{device.Description} · {device.Port}" : device.Description;

    /// <summary>The outputs as the guide's list: a diamond for the default, the device, and its port.</summary>
    void ShowOutputs()
    {
        var outputs = State.Outputs;
        var names = _outputs.Children.OfType<Button>().Select(b => b.Tag as string);
        if (!names.SequenceEqual(outputs.Select(d => d.Name)))
        {
            _outputs.Children.Clear();
            foreach (var device in outputs)
                _outputs.Children.Add(Row(device));
        }
        for (var i = 0; i < outputs.Count; i++)
        {
            var row = (Button)_outputs.Children[i];
            var chosen = outputs[i].Name == State.DefaultOutput;
            row.Classes.Set("chosen", chosen);
            if (row.Content is DockPanel { Children: [Border mark, _, StackPanel texts] })
            {
                if (chosen)
                    mark.Res(Border.BackgroundProperty, "Reika.Brush.Cyan");
                else
                    mark.ClearValue(Border.BackgroundProperty);
                mark.BorderThickness = new Thickness(chosen ? 0 : 1);
                ((TextBlock)texts.Children[0]).Text = outputs[i].Description;
                ((TextBlock)texts.Children[1]).Text = outputs[i].Port;
                texts.Children[1].IsVisible = outputs[i].Port.Length > 0;
            }
        }
        if (outputs.Count == 0 && _outputs.Children.Count == 0)
            _outputs.Children.Add(Ui.Text(() => Strings.SoundNoOutputs, "muted"));
    }

    Button Row(AudioDevice device)
    {
        var mark = new Border
        {
            Width = 10,
            Height = 10,
            Margin = new Thickness(2, 0, 2, 0),
            RenderTransform = new RotateTransform(45),
            VerticalAlignment = VerticalAlignment.Center,
        }.Res(Border.BorderBrushProperty, "Reika.Brush.LineStrong");
        var name = new TextBlock { FontWeight = FontWeight.SemiBold };
        var port = new TextBlock { FontSize = 12, Classes = { "muted" } };
        var row = new Button
        {
            Name = "Output-" + device.Name,
            Tag = device.Name,
            Classes = { "ghost" },
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            MinWidth = 360,
            Padding = new Thickness(8, 6),
            Content = new DockPanel
            {
                Children =
                {
                    mark.Docked(Dock.Left),
                    new Icon { Glyph = "volume", Size = 18, Margin = new Thickness(10, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center }.Docked(Dock.Left),
                    new StackPanel { Children = { name, port } }.AsData(),
                },
            },
        };
        // A list's rows read as text, not as links: ink, as the guide's.
        row.Res(Button.ForegroundProperty, "Reika.Brush.Ink");
        AutomationProperties.SetName(row, device.Description);
        row.Click += (_, _) =>
        {
            if (State.Outputs.FirstOrDefault(d => d.Name == device.Name) is { } now && now.Name != State.DefaultOutput)
                Set(now, (mixer, d) => mixer.SetDefault(d), $"output {now.Name}");
        };
        return row;
    }

    /// <summary>Hears the microphone while the page is shown, and stops otherwise.</summary>
    void Listen()
    {
        var want = _shown && _mixer is { Connected: true } ? Input?.Name : null;
        if (_meter?.Device == want)
            return;
        _meter?.Dispose();
        _meter = null;
        ShowLevel(0);
        if (want is null || _mixer is null)
            return;
        _meter = _mixer.Meter(Input!);
        _meter.Level += (_, level) => ShowLevel(level);
        Log.Write($"page sound: listening to {want}");
    }

    /// <summary>The ticks lit for a peak, on a scale of decibels, as ears hear it.</summary>
    internal static int Lit(double peak)
    {
        if (peak <= 0)
            return 0;
        var decibels = 20 * Math.Log10(peak);
        return (int)Math.Clamp(Math.Round((decibels + Floor) / Floor * Ticks), 0, Ticks);
    }

    void ShowLevel(double peak)
    {
        _peak = peak;
        var lit = Lit(peak);
        var on = Brush("Reika.Brush.Cyan");
        var off = Brush("Reika.Brush.Surface400");
        for (var i = 0; i < _ticks.Children.Count; i++)
            ((Border)_ticks.Children[i]).Background = i < lit ? on : off;
    }

    IBrush? Brush(string key) => _ticks.TryFindResource(key, _ticks.ActualThemeVariant, out var brush) ? brush as IBrush : null;

    public override void Flush()
    {
        _volume?.Flush();
        _balance?.Flush();
        _inputVolume?.Flush();
    }

    public override void Closing()
    {
        Flush();
        _meter?.Dispose();
        _meter = null;
        _mixer?.Dispose();
        _mixer = null;
    }

    /// <summary>Nothing here is in a file.</summary>
    public override void Defaults()
    {
    }
}
