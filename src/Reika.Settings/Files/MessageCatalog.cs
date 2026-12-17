// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Buffers.Binary;
using System.Text;

namespace Reika.Settings.Files;

/// <summary>
/// A gettext message catalog (<c>.mo</c>) of another package, read for its
/// plain messages: <c>msgid</c> to <c>msgstr</c>. Plural forms, messages with
/// a context, and empty translations are left out.
/// </summary>
static class MessageCatalog
{
    /// <summary>Where packages keep their catalogs.</summary>
    public const string DefaultRoot = "/usr/share/locale";

    /// <summary>Larger files are not read.</summary>
    const int MaxSize = 16 * 1024 * 1024;

    const uint Magic = 0x950412de;

    /// <summary>
    /// The folders a BCP 47 tag looks in, most specific first:
    /// <c>ja-JP</c> gives <c>ja_JP</c> and <c>ja</c>; <c>zh-Hant-TW</c> gives
    /// <c>zh_TW</c> and <c>zh</c>. None for an empty tag.
    /// </summary>
    public static IReadOnlyList<string> Folders(string language)
    {
        var parts = language.Split('-', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
            return [];
        var lang = parts[0].ToLowerInvariant();
        var region = parts.Skip(1).FirstOrDefault(p => p.Length == 2 || (p.Length == 3 && p.All(char.IsAsciiDigit)));
        return region is null ? [lang] : [$"{lang}_{region.ToUpperInvariant()}", lang];
    }

    /// <summary>
    /// The messages of <paramref name="domain"/> in <paramref name="language"/>,
    /// from the first of its folders that has the file; empty when none has.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Load(string domain, string language, string root = DefaultRoot)
    {
        foreach (var folder in Folders(language))
        {
            var path = Path.Combine(root, folder, "LC_MESSAGES", domain + ".mo");
            if (!File.Exists(path))
                continue;
            try
            {
                var info = new FileInfo(path);
                if (info.Length > MaxSize)
                {
                    Log.Write($"catalog: {path} is too large");
                    return Empty;
                }
                return Parse(File.ReadAllBytes(path));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException)
            {
                Log.Write($"catalog: no messages from {path}: {e.Message}");
                return Empty;
            }
        }
        return Empty;
    }

    static readonly IReadOnlyDictionary<string, string> Empty = new Dictionary<string, string>();

    /// <summary>Reads a <c>.mo</c> file in either byte order.</summary>
    /// <exception cref="FormatException">It is not one, or it is cut short.</exception>
    public static IReadOnlyDictionary<string, string> Parse(byte[] data)
    {
        if (data.Length < 20)
            throw new FormatException("too short");
        bool little;
        if (BinaryPrimitives.ReadUInt32LittleEndian(data) == Magic)
            little = true;
        else if (BinaryPrimitives.ReadUInt32BigEndian(data) == Magic)
            little = false;
        else
            throw new FormatException("not a message catalog");

        uint U32(int at)
        {
            if (at < 0 || at > data.Length - 4)
                throw new FormatException("cut short");
            var span = data.AsSpan(at, 4);
            return little ? BinaryPrimitives.ReadUInt32LittleEndian(span) : BinaryPrimitives.ReadUInt32BigEndian(span);
        }
        string? Text(int table, int index, bool plain)
        {
            var length = U32(checked(table + index * 8));
            var offset = U32(checked(table + index * 8 + 4));
            if (offset > data.Length || length > data.Length - offset)
                throw new FormatException("cut short");
            var span = data.AsSpan((int)offset, (int)length);
            // A NUL joins plural forms; 0x04 ends a context.
            if (plain && (span.Contains((byte)0) || span.Contains((byte)4)))
                return null;
            return Encoding.UTF8.GetString(span);
        }

        var revision = U32(4);
        if (revision >> 16 > 1)
            throw new FormatException($"unknown revision {revision}");
        var count = U32(8);
        var originals = U32(12);
        var translations = U32(16);
        if (count > (uint)data.Length / 8 || originals > (uint)data.Length || translations > (uint)data.Length)
            throw new FormatException("cut short");

        Dictionary<string, string> messages = new((int)count, StringComparer.Ordinal);
        for (var i = 0; i < (int)count; i++)
        {
            var id = Text((int)originals, i, plain: true);
            if (string.IsNullOrEmpty(id))
                continue;
            var text = Text((int)translations, i, plain: true);
            if (!string.IsNullOrEmpty(text))
                messages.TryAdd(id, text);
        }
        return messages;
    }
}
