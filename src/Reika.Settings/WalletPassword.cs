// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Tmds.DBus.Protocol;

namespace Reika.Settings;

/// <summary>
/// KWallet, which opens at sign-in with the login password, and keeps the old
/// one when that changes. Only its own dialog can change it, which this
/// opens; the app never hands it a password.
/// </summary>
sealed class WalletPassword(string address)
{
    const string Name = "org.kde.kwalletd6";
    const string ObjectPath = "/modules/kwalletd6";
    const string Interface = "org.kde.KWallet";

    static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);

    /// <summary>Whether it runs in this session; it is not started for this.</summary>
    public async Task<bool> IsRunningAsync()
    {
        try
        {
            using var connection = new DBusConnection(address);
            await connection.ConnectAsync().AsTask().WaitAsync(Patience);
            return await WalletAsync(connection) is { Length: > 0 };
        }
        catch (Exception e)
        {
            Log.Write($"wallet: not running ({e.GetType().Name})");
            return false;
        }
    }

    /// <summary>Opens its dialog for a new password.</summary>
    public async Task<bool> OpenDialogAsync()
    {
        try
        {
            using var connection = new DBusConnection(address);
            await connection.ConnectAsync().AsTask().WaitAsync(Patience);
            var wallet = await WalletAsync(connection);
            MessageBuffer message;
            using (var writer = connection.GetMessageWriter())
            {
                writer.WriteMethodCallHeader(Name, ObjectPath, Interface, "changePassword", "sxs", MessageFlags.NoAutoStart);
                writer.WriteString(wallet);
                writer.WriteInt64(0);
                writer.WriteString("org.reika.Settings");
                message = writer.CreateMessage();
            }
            await connection.CallMethodAsync(message).WaitAsync(Patience);
            return true;
        }
        catch (Exception e)
        {
            Log.Write($"wallet: its dialog does not open: {e.Message}");
            return false;
        }
    }

    /// <summary>The wallet that opens at sign-in.</summary>
    static Task<string> WalletAsync(DBusConnection connection)
    {
        MessageBuffer message;
        using (var writer = connection.GetMessageWriter())
        {
            writer.WriteMethodCallHeader(Name, ObjectPath, Interface, "localWallet", flags: MessageFlags.NoAutoStart);
            message = writer.CreateMessage();
        }
        return connection.CallMethodAsync(message, static (m, _) => m.GetBodyReader().ReadString()).WaitAsync(Patience);
    }
}
