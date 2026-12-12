// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia.Threading;
using Tmds.DBus.Protocol;

namespace Reika.Settings;

/// <summary>
/// One settings window per session: the app owns <c>org.reika.Settings</c>
/// on the session bus, at <c>/org/reika/Settings</c>, with
/// <c>org.reika.Settings.Open(s page)</c> (an empty page keeps the current
/// one). A second start asks the first to open its page, and ends; the
/// shell's links open pages the same way, by starting the app.
/// </summary>
sealed class Instance : IPathMethodHandler, IDisposable
{
    public const string Name = "org.reika.Settings";
    public const string ObjectPath = "/org/reika/Settings";
    public const string Interface = "org.reika.Settings";

    const string Introspection = """
        <!DOCTYPE node PUBLIC "-//freedesktop//DTD D-BUS Object Introspection 1.0//EN"
         "http://www.freedesktop.org/standards/dbus/1.0/introspect.dtd">
        <node>
          <interface name="org.reika.Settings">
            <method name="Open"><arg name="page" type="s" direction="in"/></method>
          </interface>
        </node>
        """;

    readonly DBusConnection _connection;
    readonly Action<string> _open;

    Instance(DBusConnection connection, Action<string> open)
    {
        _connection = connection;
        _open = open;
    }

    public string Path => ObjectPath;

    public bool HandlesChildPaths => false;

    /// <summary>Asks a running app to open the page; false when none answers.</summary>
    public static bool AskRunning(string address, string page)
    {
        try
        {
            using var connection = new DBusConnection(address);
            connection.ConnectAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
            MessageBuffer message;
            using (var writer = connection.GetMessageWriter())
            {
                writer.WriteMethodCallHeader(Name, ObjectPath, Interface, "Open", "s", MessageFlags.NoAutoStart);
                writer.WriteString(page);
                message = writer.CreateMessage();
            }
            connection.CallMethodAsync(message).WaitAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
            return true;
        }
        catch (Exception e) when (e is DBusErrorReplyException or DBusConnectionException or DBusConnectFailedException or TimeoutException or IOException)
        {
            return false;
        }
    }

    /// <summary>Serves <c>Open</c>, and takes the name.</summary>
    public static async Task<Instance?> StartAsync(string address, Action<string> open)
    {
        var connection = new DBusConnection(address);
        try
        {
            await connection.ConnectAsync();
            var instance = new Instance(connection, open);
            connection.AddMethodHandler(instance);
            await connection.RequestNameAsync(Name, RequestNameOptions.None);
            Log.Write($"bus: {Name}");
            return instance;
        }
        catch (Exception e) when (e is DBusErrorReplyException or DBusConnectionException or DBusConnectFailedException or IOException)
        {
            Log.Write($"bus: {Name} is not taken: {e.Message}");
            connection.Dispose();
            return null;
        }
    }

    public ValueTask HandleMethodAsync(MethodContext context)
    {
        var request = context.Request;
        if (request.InterfaceAsString == Interface && request.MemberAsString == "Open" && request.SignatureAsString == "s")
        {
            var page = request.GetBodyReader().ReadString();
            Dispatcher.UIThread.Post(() => _open(page));
            using var writer = context.CreateReplyWriter(null);
            context.Reply(writer.CreateMessage());
        }
        else if (request.InterfaceAsString == "org.freedesktop.DBus.Introspectable" && request.MemberAsString == "Introspect")
        {
            using var writer = context.CreateReplyWriter("s");
            writer.WriteString(Introspection);
            context.Reply(writer.CreateMessage());
        }
        else
        {
            context.ReplyUnknownMethodError();
        }
        return default;
    }

    public void Dispose() => _connection.Dispose();
}
