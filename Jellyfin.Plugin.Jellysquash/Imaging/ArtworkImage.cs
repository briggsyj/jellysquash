using System;
using Jellyfin.Plugin.Jellysquash.Rules;

namespace Jellyfin.Plugin.Jellysquash.Imaging;

/// <summary>
/// One local artwork file.
/// </summary>
/// <param name="Path">Absolute file path.</param>
/// <param name="Kind">Settings row.</param>
/// <param name="ItemId">Item the image belongs to (<see cref="Guid.Empty"/> when unknown).</param>
/// <param name="ItemName">Item name, for the settings page.</param>
/// <param name="ChapterIndex">Chapter number for chapter images, otherwise -1.</param>
public sealed record ArtworkImage(string Path, ArtworkKind Kind, Guid ItemId = default, string ItemName = "", int ChapterIndex = -1);
