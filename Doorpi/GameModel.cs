using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Doorpi
{
    public class GameModel
    {
        internal string HistoryEntryId { get; set; } = "";
        // Independent of the editable display name and of the library slot.
        // A replacement target starts a fresh record even when its shortcut is unchanged.
        public string StatisticsKey { get; set; } = "";
        public string StatisticsTarget { get; set; } = "";
        public string StatisticsDigest { get; set; } = "";
        internal string? ReplacementDigest { get; set; }
        internal string EvidenceKey => !string.IsNullOrWhiteSpace(StatisticsKey) ? StatisticsKey : Id;
        public string OriginalCatalogTitle { get; set; } = "";
        internal string CatalogTitle => string.IsNullOrWhiteSpace(OriginalCatalogTitle) ? Name : OriginalCatalogTitle;
        internal bool TargetIsCurrent => string.IsNullOrEmpty(StatisticsTarget) || StatisticsTarget == TargetFingerprint();
        internal string LaunchTarget => !string.IsNullOrWhiteSpace(LaunchCommand) ? LaunchCommand.Trim() :
            !string.IsNullOrWhiteSpace(LaunchUrl) ? LaunchUrl.Trim() : Path;
        internal string TargetFingerprint()
        {
            string target = !string.IsNullOrWhiteSpace(LaunchCommand) ? LaunchCommand :
                !string.IsNullOrWhiteSpace(LaunchUrl) ? LaunchUrl : Path;
            if (IsEmulated) target = string.Join('\u001f', EmulatorId, RomPath, target);
            return string.IsNullOrWhiteSpace(target) ? "" :
                Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(target.Trim().ToUpperInvariant())));
        }
        internal void StartNewStatistics()
        {
            StatisticsKey = Guid.NewGuid().ToString("N");
            StatisticsTarget = TargetFingerprint();
            StatisticsDigest = "";
            OriginalCatalogTitle = System.IO.Path.GetFileNameWithoutExtension(IsEmulated ? RomPath : LaunchTarget.Trim('"'));
            TotalPlaytimeMinutes = LastSessionMinutes = 0;
            LastPlayed = DateTime.MinValue;
        }
        public string Id { get; set; } = "";
        public long IgdbId { get; set; }
        public bool CatalogLookupHandled { get; set; }
        public bool CatalogReviewDeferred { get; set; }
        public string IgdbExecutableStamp { get; set; } = "";
        public int LocalSteamAppId { get; set; }
        public string Name { get; set; } = "";
        public string Path { get; set; } = "";
        public string LaunchUrl { get; set; } = "";
        public string LaunchCommand { get; set; } = "";
        public string EmulatorId { get; set; } = "";
        public string RomPath { get; set; } = "";
        public List<string> EmulatorDiscPaths { get; set; } = new();
        public string EmulatorDetectedName { get; set; } = "";
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public string? EmulatorIconKey { get; set; }

        internal bool IsEmulated => !string.IsNullOrWhiteSpace(EmulatorId) || !string.IsNullOrWhiteSpace(RomPath) ||
            string.Equals(Source, "emulator", StringComparison.OrdinalIgnoreCase);
        // Older library rows may contain the Windows file association instead of a game icon.
        internal string DisplayIcon => IsEmulated && string.IsNullOrEmpty(EmulatorIconKey) ? "" : IconBase64;

        public DateTime DateAdded { get; set; } = DateTime.Now;
        public string GridImage { get; set; } = "";
        public string GridHorizontalImage { get; set; } = "";
        public string GridSourceUrl { get; set; } = "";
        public string GridHorizontalSourceUrl { get; set; } = "";
        public string HeroSourceUrl { get; set; } = "";
        public string HeroImage { get; set; } = "";
        public string LogoImage { get; set; } = "";
        public long TotalPlaytimeMinutes { get; set; } = 0;
        public int LastSessionMinutes { get; set; } = 0;
        public string GridStaticImage { get; set; } = "";
        public string GridHorizontalStaticImage { get; set; } = "";
        public string HeroStaticImage { get; set; } = "";
        public string LogoStaticImage { get; set; } = "";
        public string TrailerSource { get; set; } = "";
        public string TrailerType { get; set; } = "";
        public string IconBase64 { get; set; } = "";

        public DateTime LastPlayed { get; set; }
        public bool IsPendingArtwork { get; set; } = false;
        public bool AutoAddedByBootstrap { get; set; } = false;
        public string ArtworkSource { get; set; } = "";
        public string Source { get; set; } = "";
    }

    public sealed record GameHistoryEntry
    {
        internal bool MatchesLegacySession(GameModel game) =>
            string.Equals(Name.Trim(), game.Name.Trim(), StringComparison.OrdinalIgnoreCase) &&
            TotalPlaytimeMinutes > 0 && TotalPlaytimeMinutes == game.TotalPlaytimeMinutes && LastPlayed == game.LastPlayed &&
            (string.IsNullOrWhiteSpace(Source) || string.IsNullOrWhiteSpace(game.Source) ||
             string.Equals(Source, game.Source, StringComparison.OrdinalIgnoreCase));

        public bool CatalogReviewDeferred { get; set; }
        public bool CatalogLookupHandled { get; set; }
        public string LibraryGameKey { get; set; } = "";
        public string OriginalCatalogTitle { get; set; } = "";
        public string StatisticsKey { get; set; } = "";
        public string Id { get; set; } = "";
        public int SteamAppId { get; set; }
        public long IgdbId { get; set; }
        public string Name { get; set; } = "";
        public long TotalPlaytimeMinutes { get; set; }
        public int LastSessionMinutes { get; set; }
        public DateTime FirstPlayed { get; set; } = DateTime.MinValue;
        public DateTime LastPlayed { get; set; } = DateTime.MinValue;
        public string GridImage { get; set; } = "";
        public string GridStaticImage { get; set; } = "";
        public string GridHorizontalImage { get; set; } = "";
        public string GridHorizontalStaticImage { get; set; } = "";
        public string ShowcaseVerticalImageUrl { get; set; } = "";
        public string ShowcaseVerticalLocalImage { get; set; } = "";
        public string HistoryHorizontalImageUrl { get; set; } = "";
        public string HistoryHorizontalLocalImage { get; set; } = "";
        public string ProfileBannerImageUrl { get; set; } = "";
        public string ProfileBannerLocalImage { get; set; } = "";
        public int SteamGridGameId { get; set; }
        public string IconBase64 { get; set; } = "";
        public string Source { get; set; } = "";
    }
}
