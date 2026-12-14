using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Doorpi.ProfileSync;

public static class ProfileSyncSerializer
{
    private static readonly JsonSerializerOptions StorageOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    private static readonly JsonSerializerOptions CanonicalOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    public static string SerializeProfile(CloudProfileV1 profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return JsonSerializer.Serialize(profile, StorageOptions);
    }

    public static CloudProfileV1? DeserializeProfile(string json)
        => JsonSerializer.Deserialize<CloudProfileV1>(json, StorageOptions);

    public static string SerializeState(ProfileSyncState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return JsonSerializer.Serialize(state, StorageOptions);
    }

    public static ProfileSyncState? DeserializeState(string json)
        => JsonSerializer.Deserialize<ProfileSyncState>(json, StorageOptions);

    public static string ComputeContentHash(CloudProfileV1 profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var content = CanonicalProfileContent.From(profile);
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(content, CanonicalOptions);
        return Convert.ToHexString(SHA256.HashData(json)).ToLowerInvariant();
    }

    public static string ComputeBinaryHash(ReadOnlySpan<byte> content)
        => Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant();

    private sealed class CanonicalProfileContent
    {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? CoverBase64 { get; init; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? AvatarFromGame { get; init; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public CanonicalProfileCover? Cover { get; init; }
        public int SchemaVersion { get; init; }
        public string ProfileName { get; init; } = "";
        public string PinCode { get; init; } = "";
        public string SteamGridApiKey { get; init; } = "";
        public bool ApplicationHistoryEnabled { get; init; } = true;
        public DateTimeOffset? CreatedAtUtc { get; init; }
        public long TotalPlaytimeSeconds { get; init; }
        public long TotalMediaPlaybackSeconds { get; init; }
        public CanonicalProfilePhoto ProfilePhoto { get; init; } = new();
        public IReadOnlyList<CloudGameHistoryEntryV1> Games { get; init; } = Array.Empty<CloudGameHistoryEntryV1>();
        public IReadOnlyList<CloudMediaHistoryEntryV1> MediaHistory { get; init; } = Array.Empty<CloudMediaHistoryEntryV1>();
        public IReadOnlyList<CloudControlProfileV1> ControlProfiles { get; init; } = Array.Empty<CloudControlProfileV1>();
        public IReadOnlyList<CloudControlAssignmentV1> ControlAssignments { get; init; } = Array.Empty<CloudControlAssignmentV1>();
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Steam { get; init; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? TrophyCatalogs { get; init; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public SortedDictionary<string,long>? PhantomBladeTrophies { get; init; }

        public static CanonicalProfileContent From(CloudProfileV1 profile)
            => new()
            {
                CoverBase64 = profile.SchemaVersion is >= 7 and < 8 ? profile.CoverBase64 : null,
                AvatarFromGame = profile.SchemaVersion >= 7 ? profile.AvatarFromGame : null,
                Cover = profile.SchemaVersion >= 8 ? NormalizeCover(profile.Cover) : null,
                SchemaVersion = profile.SchemaVersion,
                TrophyCatalogs = profile.TrophyCatalogs is { Count: > 0 }
                    ? ProfileSyncSerializer.ComputeBinaryHash(Encoding.UTF8.GetBytes(ProfileSyncSerializer.CatalogFingerprint(profile.TrophyCatalogs)))
                    : null,
                PhantomBladeTrophies = profile.PhantomBladeTrophies is { Count: > 0 } trophies ? new(trophies, StringComparer.Ordinal) : null,
                Steam = profile.SchemaVersion >= 6 && profile.Steam != null ? Doorpi.Steam.SteamProfileMerge.Fingerprint(profile.Steam) : null,
                ProfileName = profile.ProfileName ?? "",
                PinCode = profile.PinCode ?? "",
                SteamGridApiKey = profile.SteamGridApiKey ?? "",
                ApplicationHistoryEnabled = profile.ApplicationHistoryEnabled,
                CreatedAtUtc = NormalizeUtc(profile.CreatedAtUtc),
                TotalPlaytimeSeconds = Math.Max(0, profile.TotalPlaytimeSeconds),
                TotalMediaPlaybackSeconds = Math.Max(0, profile.TotalMediaPlaybackSeconds),
                ProfilePhoto = NormalizePhoto(profile.ProfilePhoto),
                Games = (profile.Games ?? new List<CloudGameHistoryEntryV1>())
                    .Select(NormalizeGame)
                    .OrderBy(game => game.GameKey, StringComparer.Ordinal)
                    .ThenBy(game => game.Name, StringComparer.Ordinal)
                    .ToList(),
                MediaHistory = (profile.MediaHistory ?? new List<CloudMediaHistoryEntryV1>())
                    .Select(NormalizeMedia)
                    .OrderBy(entry => entry.MediaKey, StringComparer.Ordinal)
                    .ToList(),
                ControlProfiles = (profile.ControlProfiles ?? new List<CloudControlProfileV1>())
                    .Where(item => !string.IsNullOrWhiteSpace(item.Id))
                    .Select(NormalizeControlProfile)
                    .OrderBy(item => item.Id, StringComparer.Ordinal)
                    .ToList(),
                ControlAssignments = (profile.ControlAssignments ?? new List<CloudControlAssignmentV1>())
                    .Where(item => !string.IsNullOrWhiteSpace(item.ProfileId))
                    .Select(NormalizeControlAssignment)
                    .OrderBy(item => item.TargetFingerprint, StringComparer.Ordinal)
                    .ThenBy(item => item.ProfileId, StringComparer.Ordinal)
                    .ToList()
            };

        private static CloudControlProfileV1 NormalizeControlProfile(CloudControlProfileV1 profile)
            => new()
            {
                Id = profile.Id ?? "",
                Name = profile.Name ?? "",
                Category = profile.Category ?? "web",
                TargetKind = string.Equals(profile.Id, "global-default", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(profile.Category, "global", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(profile.TargetKind, "global", StringComparison.OrdinalIgnoreCase)
                    ? "global"
                    : string.Equals(profile.Category, "store", StringComparison.OrdinalIgnoreCase) ||
                      string.Equals(profile.TargetKind, "store", StringComparison.OrdinalIgnoreCase)
                        ? "store"
                        : "media",
                BaseProfileId = profile.BaseProfileId ?? "",
                Enabled = profile.Enabled,
                MouseSensitivity = profile.MouseSensitivity,
                ScrollSensitivity = profile.ScrollSensitivity,
                MouseDeadZone = profile.MouseDeadZone,
                HasConfigurablePointerBindings = profile.HasConfigurablePointerBindings,
                HasSecondaryActivations = profile.HasSecondaryActivations,
                CreatedAtUtc = profile.CreatedAtUtc.ToUniversalTime(),
                UpdatedAtUtc = profile.UpdatedAtUtc.ToUniversalTime(),
                Bindings = (profile.Bindings ?? new List<CloudControlBindingV1>())
                    .OrderBy(binding => binding.Id, StringComparer.Ordinal)
                    .Select(binding => new CloudControlBindingV1
                    {
                        Id = binding.Id ?? "",
                        Name = binding.Name ?? "",
                        Enabled = binding.Enabled,
                        Trigger = binding.Trigger ?? "press",
                        LongPressDurationMs = Math.Clamp(binding.LongPressDurationMs, 500, 5000),
                        ControllerButtons = (binding.ControllerButtons ?? new List<string>())
                            .OrderBy(button => button, StringComparer.Ordinal).ToList(),
                        SecondaryTrigger = binding.SecondaryTrigger ?? "press",
                        SecondaryLongPressDurationMs = Math.Clamp(
                            binding.SecondaryLongPressDurationMs,
                            500,
                            5000),
                        SecondaryControllerButtons = (binding.SecondaryControllerButtons ?? new List<string>())
                            .OrderBy(button => button, StringComparer.Ordinal).ToList(),
                        Action = new CloudControlActionV1
                        {
                            Type = binding.Action?.Type ?? "keyboard",
                            VirtualKeys = binding.Action?.VirtualKeys?.ToList() ?? new List<ushort>(),
                            MouseButton = binding.Action?.MouseButton ?? "left",
                            WheelDelta = binding.Action?.WheelDelta ?? 120,
                            PointerDirection = binding.Action?.PointerDirection ?? "free",
                            PointerDistance = binding.Action?.PointerDistance ?? 24,
                            SystemCommand = binding.Action?.SystemCommand ?? ""
                        }
                    }).ToList()
            };

        private static CloudControlAssignmentV1 NormalizeControlAssignment(CloudControlAssignmentV1 assignment)
            => new()
            {
                ProfileId = assignment.ProfileId ?? "",
                TargetName = assignment.TargetName ?? "",
                TargetCategory = assignment.TargetCategory ?? "web",
                TargetFingerprint = assignment.TargetFingerprint ?? "",
                NativeAppId = assignment.NativeAppId ?? "",
                ExecutablePath = assignment.ExecutablePath ?? "",
                UpdatedAtUtc = assignment.UpdatedAtUtc.ToUniversalTime()
            };

        private static CanonicalProfilePhoto NormalizePhoto(CloudProfilePhotoV1? photo)
            => new()
            {
                HasPhoto = photo?.HasPhoto == true,
                Source = photo?.Source ?? "",
                SourceUrl = photo?.SourceUrl ?? "",
                SteamGridAssetId = photo?.SteamGridAssetId ?? 0,
                CropX = photo?.CropX ?? 0,
                CropY = photo?.CropY ?? 0,
                Zoom = photo?.Zoom > 0 ? photo.Zoom : 1,
                ContentHash = photo?.ContentHash ?? ""
            };

        private static CanonicalProfileCover NormalizeCover(CloudProfileCoverV1? cover)
            => new()
            {
                UseMostPlayedGame = cover?.UseMostPlayedGame == true,
                HasCover = cover?.HasCover == true,
                Source = cover?.Source ?? "",
                SourceUrl = cover?.SourceUrl ?? "",
                SteamGridAssetId = cover?.SteamGridAssetId ?? 0,
                ContentHash = cover?.ContentHash ?? ""
            };

        private static CloudGameHistoryEntryV1 NormalizeGame(CloudGameHistoryEntryV1 game)
            => new()
            {
                GameKey = game.GameKey ?? "",
                SteamAppId = game.SteamAppId,
                IgdbId = game.IgdbId,
                Name = game.Name ?? "",
                TotalPlaytimeSeconds = Math.Max(0, game.TotalPlaytimeSeconds),
                LastSessionSeconds = Math.Max(0, game.LastSessionSeconds),
                FirstPlayedUtc = NormalizeUtc(game.FirstPlayedUtc),
                LastPlayedUtc = NormalizeUtc(game.LastPlayedUtc),
                ShowcaseVerticalImageUrl = game.ShowcaseVerticalImageUrl ?? "",
                HistoryHorizontalImageUrl = game.HistoryHorizontalImageUrl ?? "",
                ProfileBannerImageUrl = game.ProfileBannerImageUrl ?? "",
                SteamGridGameId = game.SteamGridGameId
            };

        private static CloudMediaHistoryEntryV1 NormalizeMedia(CloudMediaHistoryEntryV1 entry)
            => new()
            {
                MediaKey = entry.MediaKey ?? "",
                AppId = entry.AppId ?? "",
                AppName = entry.AppName ?? "",
                Category = entry.Category ?? "",
                ContentTitle = entry.ContentTitle ?? "",
                CreatorName = entry.CreatorName ?? "",
                AlbumTitle = entry.AlbumTitle ?? "",
                SeriesTitle = entry.SeriesTitle ?? "",
                SeasonTitle = entry.SeasonTitle ?? "",
                EpisodeNumber = entry.EpisodeNumber ?? "",
                ContentType = entry.ContentType ?? "",
                PageUrl = entry.PageUrl ?? "",
                TitleSource = entry.TitleSource ?? "",
                MediaSessionAvailable = entry.MediaSessionAvailable,
                ArtworkRemoteUrl = entry.ArtworkRemoteUrl ?? "",
                ArtworkSource = entry.ArtworkSource ?? "",
                MetadataCapturedUtc = NormalizeUtc(entry.MetadataCapturedUtc),
                TotalPlaybackSeconds = Math.Max(0, entry.TotalPlaybackSeconds),
                PermanentlyExcluded = entry.PermanentlyExcluded,
                LastSessionSeconds = Math.Max(0, entry.LastSessionSeconds),
                DailyPlaybackDate = entry.DailyPlaybackDate ?? "",
                DailyPlaybackSeconds = Math.Max(0, entry.DailyPlaybackSeconds),
                SessionCount = Math.Max(0, entry.SessionCount),
                LastPositionSeconds = Math.Max(0, entry.LastPositionSeconds),
                DurationSeconds = Math.Max(0, entry.DurationSeconds),
                FirstPlayedUtc = NormalizeUtc(entry.FirstPlayedUtc),
                LastPlayedUtc = NormalizeUtc(entry.LastPlayedUtc)
            };

        private static DateTimeOffset? NormalizeUtc(DateTimeOffset? value)
            => value?.ToUniversalTime();
    }

    // Keep cloud-content hashing independent from the merge engine. This project is also
    // used by the recovery path, where only serialization contracts are linked.
    private static string CatalogFingerprint(Dictionary<int, Doorpi.Steam.SteamGameData> catalogs)
    {
        var canonical = catalogs
            .OrderBy(entry => entry.Key)
            .Select(entry => new
            {
                Key = entry.Key,
                Game = entry.Value == null ? null : new
                {
                    entry.Value.Id,
                    entry.Value.AppId,
                    entry.Value.Name,
                    AchievementsCheckedUtc = entry.Value.AchievementsCheckedUtc?.ToUniversalTime(),
                    Achievements = entry.Value.Achievements
                        .OrderBy(achievement => achievement.ApiName, StringComparer.Ordinal)
                        .Select(achievement => new
                        {
                            achievement.Id,
                            achievement.AppId,
                            achievement.ApiName,
                            achievement.Name,
                            achievement.Description,
                            achievement.Unlocked,
                            achievement.UnlockTimeUnix,
                            achievement.IconFile,
                            achievement.IconUrl,
                            achievement.GlobalUnlockPercent
                        })
                }
            });
        return JsonSerializer.Serialize(canonical, CanonicalOptions);
    }

    private sealed class CanonicalProfilePhoto
    {
        public bool HasPhoto { get; init; }
        public string Source { get; init; } = "";
        public string SourceUrl { get; init; } = "";
        public int SteamGridAssetId { get; init; }
        public double CropX { get; init; }
        public double CropY { get; init; }
        public double Zoom { get; init; } = 1;
        public string ContentHash { get; init; } = "";
    }

    private sealed class CanonicalProfileCover
    {
        public bool UseMostPlayedGame { get; init; }
        public bool HasCover { get; init; }
        public string Source { get; init; } = "";
        public string SourceUrl { get; init; } = "";
        public int SteamGridAssetId { get; init; }
        public string ContentHash { get; init; } = "";
    }
}
