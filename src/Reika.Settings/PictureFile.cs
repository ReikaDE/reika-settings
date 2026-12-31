// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Reika.UI.Controls;

namespace Reika.Settings;

/// <summary>The file dialog for a picture, and the picture made of it for accountsservice.</summary>
static class PictureFile
{
    /// <summary>Its width and height at most. Even as noise it is under accountsservice's limit of 1 MB.</summary>
    public const int Size = 384;

    /// <summary>The desktop's file dialog; null when canceled.</summary>
    public static async Task<string?> ChooseAsync(Control from)
    {
        if (TopLevel.GetTopLevel(from)?.StorageProvider is not { } storage)
            return null;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Strings.UsersPictureChoose,
            SuggestedStartLocation = await storage.TryGetWellKnownFolderAsync(WellKnownFolder.Pictures),
            FileTypeFilter =
            [
                new FilePickerFileType(Strings.UsersPictureFiles)
                {
                    Patterns = ["*.png", "*.jpg", "*.jpeg", "*.webp", "*.gif", "*.bmp"],
                    MimeTypes = ["image/png", "image/jpeg", "image/webp", "image/gif", "image/bmp"],
                },
            ],
        });
        return files.Count == 0 ? null : files[0].TryGetLocalPath();
    }

    /// <summary>
    /// Makes the square picture in a file that only this user can read, in
    /// <paramref name="folder"/>; the caller deletes it. Null when the file
    /// is no picture that can be read.
    /// </summary>
    public static string? Make(string file, string folder)
    {
        if (SquarePicture.Make(file, Size) is not { } png)
            return null;
        var path = Path.Combine(folder, $"reika-picture-{Guid.NewGuid():N}.png");
        using var stream = new FileStream(path, new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite,
        });
        stream.Write(png);
        return path;
    }
}
