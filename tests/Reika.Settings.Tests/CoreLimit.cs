// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Reika.Settings.Tests;

/// <summary>The core dump limit the private bus and audio server need.</summary>
static class CoreLimit
{
    public const string Reason =
        "The core dump limit cannot be 1 here (a package build), so the private bus or audio server could crash into the machine's crash log.";

    /// <summary>
    /// Whether the hard limit for core dumps allows the 1 byte the private
    /// bus and audio server run with (<c>prlimit --core=1:1</c>, which keeps
    /// a crash out of the machine's crash handler; 0 does not). In a package
    /// build's chroot it is 0, and cannot be raised.
    /// </summary>
    public static bool AllowsOne()
    {
        foreach (var line in File.ReadLines("/proc/self/limits"))
        {
            if (!line.StartsWith("Max core file size", StringComparison.Ordinal))
                continue;
            var words = line["Max core file size".Length..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return words.Length >= 2 && (words[1] == "unlimited" || (long.TryParse(words[1], out var hard) && hard >= 1));
        }
        return false;
    }
}
