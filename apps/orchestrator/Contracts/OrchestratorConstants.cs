namespace AudioOrchestrator.Contracts;

public static class OrchestratorConstants
{
    public const string FifoBaseDir = "/tmp/audio_fifos";
    
    // Container name prefixes
    public const string ContainerPrefix = "orch_";
    public const string RadioContainerPrefix = "orch_radio_";
    public const string SpotifyContainerPrefix = "orch_spotify_";
    
    // Stream/FIFO path prefixes
    public const string RadioPrefix = "radio_";
    public const string SpotifyPrefix = "spotify_";
    public const string AnnouncementStreamId = "announcement";
    public const string AnnouncementFifoPath = $"{FifoBaseDir}/announcement";

    // Spotify Snapcast stream parameters
    public const int SpotifyIdleThresholdMs = 30000;
    public const int SpotifyDryoutMs = 2000;

    /// <summary>Builds the Snapserver pipe URI for a Spotify source stream.</summary>
    public static string BuildSpotifyStreamUri(string fifoPath, string streamId) =>
        $"pipe://{fifoPath}?name={streamId}&sampleformat=44100:16:2&idle_threshold_ms={SpotifyIdleThresholdMs}&dryout_ms={SpotifyDryoutMs}&chunk_ms=20";
    
    // Persistence
    public const string LibrespotCacheVolume = "librespot_cache";

    // Docker Images & Repositories
    public const string SpotifyRepository = "slaesh/librespot-server";
    public const string DefaultSpotifyNodeImage = "ghcr.io/slaesh/librespot-server:0.3.1";
    public const string DefaultFfmpegImage = "jrottenberg/ffmpeg:4.1-alpine";
    public const string DefaultAudalaxyPluginImage = "ghcr.io/slaesh/radio-node-audalaxy:latest";

    public static string ExtractImageTag(string? image, string defaultVersion = "")
    {
        if (string.IsNullOrWhiteSpace(image)) return defaultVersion;
        var lastColon = image.LastIndexOf(':');
        if (lastColon >= 0 && !image[lastColon..].Contains('/'))
        {
            var tag = image[(lastColon + 1)..].Trim().TrimStart('v', 'V');
            if (!string.IsNullOrWhiteSpace(tag))
            {
                return tag;
            }
        }
        return defaultVersion;
    }
}
