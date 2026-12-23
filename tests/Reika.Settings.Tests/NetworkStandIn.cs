// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.Services.Network;
using Reika.Services.Tests;
using Tmds.DBus.Protocol;

namespace Reika.Settings.Tests;

/// <summary>
/// The stand-in for NetworkManager, with a few networks, one of them
/// connected, which can also refuse changes. Never the machine's: that
/// would forget its networks.
/// </summary>
sealed class NetworkStandIn : IPathMethodHandler
{
    NetworkStandIn(NetworkManagerStandIn manager) => Manager = manager;

    public NetworkManagerStandIn Manager { get; }

    /// <summary>Changes of saved networks fail, as without the administrator's password.</summary>
    public bool Refuse { get; set; }

    public string Path => Manager.Path;

    public bool HandlesChildPaths => true;

    /// <param name="connection">Where it is.</param>
    /// <param name="address">The same bus, to connect to a network.</param>
    /// <param name="networks">With saved networks; without, there are none.</param>
    public static async Task<NetworkStandIn> StartAsync(DBusConnection connection, string address, bool networks = true)
    {
        var network = new NetworkStandIn(new NetworkManagerStandIn(connection));
        if (networks)
        {
            network.Manager.AddPoint("Chiba-Net", 82);
            network.Manager.AddSaved("Chiba-Net", "bbbbbbbb");
            network.Manager.AddSaved("Neon Free", null);
            network.Manager.AddSaved("Jarre de Thé", "cccccccc");
        }
        connection.AddMethodHandler(network);
        await connection.RequestNameAsync(NetworkManagerStandIn.Name);
        if (!networks)
            return network;
        await using var service = new NetworkService(address);
        await service.StartAsync();
        Assert.Equal(JoinResult.Joined, await service.JoinSavedAsync(service.State.Saved.Single(s => s.Name == "Chiba-Net").Id));
        return network;
    }

    public ValueTask HandleMethodAsync(MethodContext context)
    {
        if (!Refuse || context.Request.MemberAsString is not ("Update2" or "Delete"))
            return Manager.HandleMethodAsync(context);
        context.ReplyError("org.freedesktop.NetworkManager.Settings.PermissionDenied", "refused");
        return default;
    }
}
