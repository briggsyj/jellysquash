using System;
using System.IO;

namespace Jellyfin.Plugin.Jellysquash.Profiles;

/// <summary>A profile picture worth telling the administrator about.</summary>
/// <param name="UserId">The user.</param>
/// <param name="UserName">The user's name.</param>
/// <param name="Bytes">File size.</param>
/// <param name="Format">Format read from the file's first bytes, e.g. "PNG", or "Unknown".</param>
/// <param name="TooLarge">Over <see cref="ProfilePictureCheck.MaxBytes"/>.</param>
/// <param name="WrongFormat">Not JPEG, PNG or WebP.</param>
public sealed record ProfilePictureWarning(Guid UserId, string UserName, long Bytes, string Format, bool TooLarge, bool WrongFormat);

/// <summary>
/// Decides whether a user's profile picture is too large or in a poor format. Read only:
/// profile pictures are never changed.
/// </summary>
public static class ProfilePictureCheck
{
    /// <summary>The largest profile picture that raises no warning.</summary>
    public const long MaxBytes = 100 * 1024;

    /// <summary>Checks one user's picture.</summary>
    /// <param name="userId">The user.</param>
    /// <param name="userName">The user's name.</param>
    /// <param name="path">The picture's file, or <c>null</c> when the user has none.</param>
    /// <returns>The warning, or <c>null</c> when there is nothing to say or the file can't be read.</returns>
    public static ProfilePictureWarning? Check(Guid userId, string userName, string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return null;
        }

        try
        {
            using var stream = File.OpenRead(path);
            Span<byte> header = stackalloc byte[12];
            var read = stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false);
            var format = FormatOf(header[..read]);
            var tooLarge = stream.Length > MaxBytes;
            var wrongFormat = format is not ("JPEG" or "PNG" or "WebP");
            return tooLarge || wrongFormat
                ? new ProfilePictureWarning(userId, userName, stream.Length, format, tooLarge, wrongFormat)
                : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // The file's contents, not its extension: an upload keeps whatever type the client claimed.
    private static string FormatOf(ReadOnlySpan<byte> header)
    {
        if (header.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]))
        {
            return "JPEG";
        }

        if (header.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47]))
        {
            return "PNG";
        }

        if (header.Length >= 12 && header.StartsWith("RIFF"u8) && header[8..12].SequenceEqual("WEBP"u8))
        {
            return "WebP";
        }

        if (header.StartsWith("GIF8"u8))
        {
            return "GIF";
        }

        if (header.StartsWith("BM"u8))
        {
            return "BMP";
        }

        if (header.StartsWith((ReadOnlySpan<byte>)[0x49, 0x49, 0x2A, 0x00]) || header.StartsWith((ReadOnlySpan<byte>)[0x4D, 0x4D, 0x00, 0x2A]))
        {
            return "TIFF";
        }

        return "Unknown";
    }
}
