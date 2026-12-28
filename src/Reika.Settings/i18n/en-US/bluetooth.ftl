# SPDX-FileCopyrightText: 2026 ReikaDE contributors
# SPDX-License-Identifier: GPL-3.0-or-later

# Settings > Bluetooth. The words are the shell's Bluetooth applet's.

bluetooth-on = On
bluetooth-off = Off
# While it is turned on or off.
bluetooth-turning = Changing…
# Whether other devices can find this computer, and the name they see.
bluetooth-visible = Visible
bluetooth-visible-as = Visible as { $name }
bluetooth-visible-hint = Other devices can find this computer while this page is open, for three minutes at most.
bluetooth-switched-off = Bluetooth is turned off by a switch on the computer
bluetooth-turn-failed = Bluetooth could not be turned on. Try again.
bluetooth-no-service = Bluetooth is not available: this computer has no adapter for it, or BlueZ (bluetoothd) is not running.

## The devices, and the search for more

bluetooth-devices = Devices
bluetooth-off-devices = Bluetooth is off. Turn it on to see your devices.
bluetooth-none = No paired devices yet.
bluetooth-add = Add a device…
bluetooth-nearby = Nearby
bluetooth-searching = Searching…
bluetooth-search-again = Search again
bluetooth-nothing = No devices found. Put the device in pairing mode and search again.
bluetooth-unnamed = { $count ->
        [one] One device without a name is hidden.
       *[other] { $count } devices without names are hidden.
    }

## A device's state

bluetooth-connected = Connected
bluetooth-not-connected = Not connected
bluetooth-connecting = Connecting…
bluetooth-disconnecting = Disconnecting…
bluetooth-pairing = Pairing…
bluetooth-pair-failed = Couldn't pair
bluetooth-connect-failed = Couldn't connect
bluetooth-battery = { $value }%
bluetooth-battery-low = { $value }% · low

## What a device nearby is

bluetooth-kind-mouse = Mouse
bluetooth-kind-keyboard = Keyboard
bluetooth-kind-headphones = Headphones
bluetooth-kind-speaker = Speaker
bluetooth-kind-phone = Phone
bluetooth-kind-computer = Computer
bluetooth-kind-gamepad = Game controller
bluetooth-kind-tablet = Drawing tablet
bluetooth-kind-other = Other device

## What can be done with a device

bluetooth-pair = Pair
bluetooth-connect = Connect
bluetooth-disconnect = Disconnect
bluetooth-forget = Forget
bluetooth-cancel = Cancel
bluetooth-try-again = Try again
bluetooth-close = Close
# The same for screen readers, with the device's name. $action: one of the
# above.
bluetooth-action = { $action }: { $name }
bluetooth-failed = The change did not work.

## Pairing. $name: the device's name.

# The code follows, and the two buttons below.
bluetooth-compare = Check that { $name } shows this code.
# The same, where the device asked and not the user.
bluetooth-asked-compare = { $name } wants to pair. Check that it shows this code.
bluetooth-codes-match = Codes match, pair
# The device asked, and has no code.
bluetooth-asked = { $name } wants to pair with this computer.
bluetooth-allow = Allow
bluetooth-refuse = Don't allow
# The code follows.
bluetooth-type = Type this code on { $name }, then press Enter.
bluetooth-waiting-keyboard = Waiting for the keyboard…
bluetooth-waiting-device = Waiting for the device…
# The code, for screen readers. $code: its digits, one by one.
bluetooth-code = Code { $code }

## What did not work. $name: the device's name.

bluetooth-pair-try-again = Couldn't pair with { $name }. Make sure it's in pairing mode and close by, then try again.
bluetooth-pair-refused = { $name } did not accept the pairing, or the code was wrong.
bluetooth-pair-pin = { $name } needs a PIN typed on this computer, which is not supported yet.
bluetooth-connect-try-again = Couldn't connect to { $name }. Make sure it's turned on and close by, then try again.
# "Forget" is the button below.
bluetooth-connect-forgotten = { $name } doesn't know this computer anymore. Forget it here, then pair it again.
bluetooth-connect-nothing = { $name } offers nothing that this computer can connect to.

## The questions before a device is forgotten, and before the mouse or
## keyboard in use stops working; the devices' names are above the text.

bluetooth-forget-title = Forget this device?
bluetooth-forget-text = It is disconnected. To use it again, you have to pair it again.
bluetooth-disconnect-title = Disconnect this device?
bluetooth-turn-off-title = Turn off Bluetooth?
bluetooth-input-text = You need another mouse or keyboard to go on.
bluetooth-turn-off = Turn off
