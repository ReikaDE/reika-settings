// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace Reika.Settings;

/// <summary>The app's styles, over Reika's theme.</summary>
sealed class SettingsStyles : Styles
{
    public SettingsStyles() => AvaloniaXamlLoader.Load(this);
}
