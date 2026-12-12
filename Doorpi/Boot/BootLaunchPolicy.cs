namespace Doorpi;

internal static class BootLaunchPolicy
{
    // The local document announces its handlers after DOMContentLoaded and two frames.
    // A health probe alone cannot replace that signal until navigation has finished.
    internal static bool CanSendInitialProfiles(bool shellReady, bool frontendReady,
        bool navigationCompleted, bool webViewHealthy, bool recovering) =>
        !recovering && shellReady && (frontendReady || (navigationCompleted && webViewHealthy));

    // A saved preference describes the next logon, not every subsequent launch.
    // Capture this once, before shell preparation changes the environment.
    internal static bool RequiresInProcessPreparation(bool immersiveConfigured,
        bool presentationAlreadyManaged, bool explorerAvailable) =>
        immersiveConfigured && !presentationAlreadyManaged && !explorerAvailable;
}
