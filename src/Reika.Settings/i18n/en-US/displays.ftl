# SPDX-FileCopyrightText: 2026 ReikaDE contributors
# SPDX-License-Identifier: GPL-3.0-or-later

# Settings > Displays.

displays-arrangement = Arrangement
displays-arrangement-hint = Drag screens to match your desk. The panel follows the primary display.
# On a screen in the arrangement that is turned off.
displays-off = Off
displays-use = Use this display
displays-last-one = The only display that is on stays on.
displays-primary-stays = The primary display stays on. Make another one primary first.
displays-resolution = Resolution
displays-refresh = Refresh rate
# $value: a refresh rate, as 59.95 or 120.
displays-hertz = { $value } Hz
displays-scale = Scale
# $value: a scale in percent, as 125.
displays-percent = { $value }%
displays-primary = Primary display
displays-primary-hint = The full panel and the desktop's icons are there.
displays-make-primary = Make primary
displays-is-primary = Primary · panel here
displays-vrr = Adaptive sync
displays-vrr-off = Off
displays-vrr-on = Always
displays-vrr-fullscreen = Fullscreen only
displays-vrr-hint = Lets games and videos set the refresh rate, against tearing and stutter. With “Fullscreen only”, the desktop keeps a steady rate.
displays-bit-depth = Color depth
# $value: bits per color, 8 or 10.
displays-bits = { $value } bits
displays-bit-depth-hint = 10 bits give smoother gradients when the monitor and its cable carry them.
displays-fixed = Some of these settings are set in config.toml, which wins.
# $inches: a screen's diagonal, as 27.
displays-inches = { $inches }″
displays-unavailable = The compositor does not let Settings arrange displays here. Reika's session allows it.
displays-none = No displays are connected.

# Night light, below the displays. It applies right away, unlike the layout.
displays-night-light = Night light
displays-night-use = Warmer colors
displays-night-hint = On every display, right away. Screenshots keep their true colors.
displays-night-schedule = When
displays-night-sun = Sunset to sunrise
displays-night-times = Set times
displays-night-always = Always
displays-night-sun-hint = By the sun in the main city of your time zone.
# Before the first of two times; the second time follows displays-night-to.
displays-night-from = From
displays-night-to = to
displays-night-temperature = Color temperature
# $value: kelvins, as 4000.
displays-night-kelvin = { $value } K
displays-night-temperature-hint = Lower is warmer. A new color shows for a few seconds, in the daytime too.

# The footer.
displays-on-apply = Changes to the displays take effect when you apply them.
displays-not-applied = Not applied yet.
displays-apply = Apply
displays-reset = Reset
displays-failed = These settings did not work, so nothing changed.
displays-cancelled = The displays changed meanwhile. Check the settings, then apply them again.
displays-reverted = The display settings from before are back.
displays-monitors-changed = A display was connected or disconnected, so the settings from before are back.

# The question after Apply.
displays-keep-title = Keep these display settings?
# $seconds: the time left.
displays-keep-text = If you can’t see this, do nothing. Your screens go back to how they were in { $seconds } s.
displays-keep = Keep changes
displays-revert = Revert
