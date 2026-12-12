// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Reika.Settings;

/// <summary>What the app did, on standard output: the journal in a session, and what tests read.</summary>
static class Log
{
    static readonly Lock Gate = new();

    public static void Write(string line)
    {
        lock (Gate)
            Console.Out.WriteLine(line);
    }
}
