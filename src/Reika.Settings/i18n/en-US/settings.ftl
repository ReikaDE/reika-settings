# SPDX-FileCopyrightText: 2026 ReikaDE contributors
# SPDX-License-Identifier: GPL-3.0-or-later

# The settings app: its window, sidebar, search, and footers.

settings-title = Settings
settings-search = Search settings
settings-results = Results
# $query: what was typed in the search field.
settings-no-results = Nothing matches “{ $query }”. Try a shorter word.
settings-right-away = Changes apply right away.
settings-defaults = Defaults
# A change could not be written. $reason: why, from the system.
settings-not-saved = Not saved: { $reason }
# $file: a file name, as config.toml; $line: a line number.
settings-mistake-at = { $file }, line { $line }
# A settings file has a mistake, so the program that reads it uses its
# previous settings, and the app changes nothing in it. $where: the file
# (and line); $reason: the mistake.
settings-mistake = { $where } has a mistake: { $reason }. Fix it in the file to change these settings here.

# The sidebar's groups.
group-personalization = Personalization
group-hardware = Hardware
group-connections = Connections
group-system = System

# Page names.
page-appearance = Appearance
page-displays = Displays
page-panel = Panel & taskbar
page-windows = Window behavior
page-sound = Sound
page-input = Input devices
page-region = Region & language
page-network = Network
page-bluetooth = Bluetooth
page-users = Users
page-datetime = Date & time
page-power = Power

# A switch whose field label already names the setting.
settings-on = On
settings-off = Off
