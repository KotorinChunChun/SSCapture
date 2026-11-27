using SSCapture.Services;

namespace SSCapture.Recording;

internal static class RecordingWorkspace
{
    internal const string Prefix = "recording-";
    internal const string CompletedMarker = ".completed";

    internal static void MarkCompleted(string sessionDirectory)
    {
        if (!IsSafeDirectory(sessionDirectory)) return;
        try { File.WriteAllText(Path.Combine(sessionDirectory, CompletedMarker), DateTimeOffset.UtcNow.ToString("O")); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    internal static bool CanReclaimImmediately(OutputDestination destination, AppSettings settings) =>
        !destination.HasFlag(OutputDestination.Clipboard) &&
        (destination.HasFlag(OutputDestination.File) || !settings.ShowCaptureNotification);

    internal static void PreserveForRecovery(string workRoot, string outputFilePath)
    {
        if (FindSessionDirectory(workRoot, outputFilePath) is not { } session) return;
        string marker = Path.Combine(session, CompletedMarker);
        try { if (File.Exists(marker)) File.Delete(marker); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    internal static void ReclaimCompletedSession(string workRoot, string outputFilePath)
    {
        if (FindSessionDirectory(workRoot, outputFilePath) is not { } session) return;
        if (!File.Exists(Path.Combine(session, CompletedMarker))) return;
        DeleteDirectoryBestEffort(session);
    }

    internal static void CleanupCompletedSessions(string workRoot)
    {
        if (!IsSafeDirectory(workRoot)) return;
        string[] candidates;
        try { candidates = Directory.GetDirectories(workRoot, Prefix + "*"); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return; }
        foreach (string candidate in candidates)
        {
            if (!IsSessionDirectoryName(Path.GetFileName(candidate)) || !IsSafeDirectory(candidate)) continue;
            if (!File.Exists(Path.Combine(candidate, CompletedMarker))) continue;
            DeleteDirectoryBestEffort(candidate);
        }
    }

    internal static void CleanupIntermediateParts(string sessionDirectory, IReadOnlyList<string> parts, string finalOutput)
    {
        if (!File.Exists(finalOutput) || !IsSafeDirectory(sessionDirectory)) return;
        string fullSession = Path.TrimEndingDirectorySeparator(Path.GetFullPath(sessionDirectory));
        string sessionPrefix = fullSession + Path.DirectorySeparatorChar;
        string fullFinal = Path.GetFullPath(finalOutput);
        foreach (string part in parts)
        {
            string fullPart = Path.GetFullPath(part);
            if (string.Equals(fullPart, fullFinal, StringComparison.OrdinalIgnoreCase) ||
                !fullPart.StartsWith(sessionPrefix, StringComparison.OrdinalIgnoreCase))
                continue;
            string? parent = Path.GetDirectoryName(fullPart);
            if (parent is not null && !string.Equals(Path.TrimEndingDirectorySeparator(parent), fullSession, StringComparison.OrdinalIgnoreCase)
                && parent.StartsWith(sessionPrefix, StringComparison.OrdinalIgnoreCase) && !fullFinal.StartsWith(Path.TrimEndingDirectorySeparator(parent) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                DeleteDirectoryBestEffort(parent);
                continue;
            }
            try { if (File.Exists(fullPart) && (File.GetAttributes(fullPart) & FileAttributes.ReparsePoint) == 0) File.Delete(fullPart); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    internal static string? FindSessionDirectory(string workRoot, string outputFilePath)
    {
        if (string.IsNullOrWhiteSpace(workRoot) || string.IsNullOrWhiteSpace(outputFilePath)) return null;
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(workRoot));
        string rootPrefix = root + Path.DirectorySeparatorChar;
        string current = Path.GetFullPath(outputFilePath);
        if (!current.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase)) return null;
        for (string? dir = Path.GetDirectoryName(current); dir is not null && dir.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase); dir = Path.GetDirectoryName(dir))
        {
            string? parent = Path.GetDirectoryName(dir);
            if (parent is not null && string.Equals(Path.TrimEndingDirectorySeparator(parent), root, StringComparison.OrdinalIgnoreCase))
                return IsSessionDirectoryName(Path.GetFileName(dir)) && IsSafeDirectory(dir) ? dir : null;
        }
        return null;
    }

    private static bool IsSessionDirectoryName(string name) =>
        name.StartsWith(Prefix, StringComparison.Ordinal) && Guid.TryParseExact(name.AsSpan(Prefix.Length), "N", out _);

    private static bool IsSafeDirectory(string path)
    {
        try { return Directory.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return false; }
    }

    private static void DeleteDirectoryBestEffort(string directory)
    {
        if (!IsSafeDirectory(directory)) return;
        try
        {
            foreach (string entry in Directory.EnumerateFileSystemEntries(directory, "*", SearchOption.AllDirectories))
                if ((File.GetAttributes(entry) & FileAttributes.ReparsePoint) != 0) return;
            Directory.Delete(directory, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
