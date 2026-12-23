// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.Services.Tests;
using Tmds.DBus.Protocol;

namespace Reika.Settings.Tests;

/// <summary>The stand-in for timedated, with every zone this computer has. Never the machine's: that would move its clock.</summary>
sealed class ClockStandIn(TimeStandIn time) : IPathMethodHandler
{
    public string Path => time.Path;

    public bool HandlesChildPaths => false;

    public static async Task<TimeStandIn> StartAsync(DBusConnection connection)
    {
        var time = new TimeStandIn(connection);
        connection.AddMethodHandler(new ClockStandIn(time));
        await connection.RequestNameAsync(TimeStandIn.Name);
        return time;
    }

    public ValueTask HandleMethodAsync(MethodContext context)
    {
        if (context.Request.MemberAsString != "ListTimezones")
            return time.HandleMethodAsync(context);
        using var writer = context.CreateReplyWriter("as");
        writer.WriteArray(TimeZoneInfo.GetSystemTimeZones().Select(z => z.Id).ToArray());
        context.Reply(writer.CreateMessage());
        return default;
    }
}
