# SPDX-FileCopyrightText: 2026 ReikaDE contributors
# SPDX-License-Identifier: GPL-3.0-or-later

# Settings > Date & time.

## Date and time patterns of .NET: "dddd" is the weekday, "MMMM" the month,
## "d" the day, "yyyy" the year, "HH" and "mm" the hours and minutes, "h"
## the hours from 1 to 12, "tt" AM or PM.

datetime-time-24 = HH:mm
datetime-time-12 = h:mm tt
datetime-date = dddd, MMMM d, yyyy

datetime-clock-section = Clock
datetime-automatic = Set automatically
datetime-automatic-on = Use network time
datetime-synchronized = The clock is set from the network.
datetime-not-synchronized = Waiting for the network's time.
datetime-no-network-time = No service for network time is installed.
datetime-zone = Time zone
# $zone: a city, as Tokyo; $offset: from UTC, as UTC+09:00.
datetime-zone-offset = { $zone } · { $offset }
datetime-zone-change = Change…
datetime-zone-hint = The panel's clock follows at once. Programs that are open may show the old time zone until you start them again.
datetime-administrator = These settings are the same for every user. Changing one asks for an administrator's password.
datetime-not-allowed = Not changed: the password was not given.
datetime-failed = The change did not work.
datetime-no-service = The time settings of this computer cannot be reached.

## Choosing the time zone

datetime-choose = Time zone
datetime-choose-search = Search for a city or country
datetime-choose-none = Nothing matches. Try the country, or a large city in the same time zone.
datetime-choose-cancel = Cancel
datetime-choose-set = Set time zone
