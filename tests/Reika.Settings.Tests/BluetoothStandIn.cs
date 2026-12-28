// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.Services.Tests;
using Tmds.DBus.Protocol;

namespace Reika.Settings.Tests;

/// <summary>
/// The Bluetooth of the page's tests, on a private bus. In the page's order:
/// a mouse and a keyboard that are connected, a phone and headphones that
/// are paired, and nearby a phone, a keyboard, and a speaker.
/// </summary>
static class BluetoothStandIn
{
    public static async Task<BlueZStandIn> StartAsync(DBusConnection connection, bool devices = true)
    {
        var bluez = new BlueZStandIn(connection);
        if (devices)
        {
            bluez.AddPaired("Hosaka mouse", "input-mouse", connected: true, battery: 38);
            bluez.AddPaired("Ono-Sendai deck", "input-keyboard", connected: true, battery: 12);
            bluez.AddPaired("Molly's phone", "phone");
            bluez.AddPaired("Sense/Net buds", "audio-headset");
            bluez.AddNearby("Braun keyboard", "input-keyboard", PairWith.Type);
            bluez.AddNearby("Case's phone", "phone", PairWith.Compare);
            bluez.AddNearby("Villa Straylight speaker", "audio-card");
            bluez.AddNearby(null);
        }
        connection.AddMethodHandler(bluez);
        await connection.RequestNameAsync(BlueZStandIn.Name);
        return bluez;
    }
}
