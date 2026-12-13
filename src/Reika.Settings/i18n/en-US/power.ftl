# SPDX-FileCopyrightText: 2026 ReikaDE contributors
# SPDX-License-Identifier: GPL-3.0-or-later

# Settings > Power.

power-profile-section = Power profile
power-profile = Profile
power-profile-saver = Power saver
power-profile-balanced = Balanced
power-profile-performance = Performance
power-profile-warm = Uses more power and runs warmer.
# The computer holds performance back. $why: power-profiles-daemon's reason, as lap-detected.
power-profile-held = Held back by the computer ({ $why }).

power-idle-section = When idle
power-screen-off = Turn off the screen
power-screen-off-hint = The screen dims a little before, and locks a minute after.
power-plugged = Plugged in
power-on-battery = On battery
power-never = Never
power-minutes = { $minutes ->
        [one] 1 minute
       *[other] { $minutes } minutes
    }
power-sleep-when-idle = Sleep when idle
power-sleep-on = Let the computer sleep
power-sleep-s2idle = Off by default here: this computer only has s2idle sleep, which may save little power and has broken programs before.
power-sleep-after = Sleep

power-buttons-section = Buttons and lid
power-button = Power button
power-button-prompt = Show the power prompt
power-button-sleep = Sleep
power-button-shutdown = Shut down
power-button-nothing = Do nothing
power-button-hint = The power prompt lets you lock, sleep, log out, restart, or shut down.
power-lid = Closing the lid
power-lid-sleep = Sleep
power-lid-lock = Lock the screen
power-lid-nothing = Do nothing
power-lid-hint = Not while an external monitor is in use.

power-battery-section = Battery
power-charge-limit = Charge limit
# $percent: where charging stops, as 80.
power-charge-limit-on = Stop charging at { $percent }%
# $start: where charging starts again, as 75.
power-charge-limit-hint = Keeps the battery healthy if the laptop is usually plugged in. Charging starts again below { $start }%.
power-charge-limit-failed = The charge limit could not be changed.
