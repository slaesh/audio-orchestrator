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

    // Media Snapcast stream parameters (Spotify & Radio)
    public const int MediaIdleThresholdMs = 30000;
    public const int MediaDryoutMs = 2000;

    /// <summary>Builds the Snapserver pipe URI for a continuous media stream (Spotify or Radio).</summary>
    public static string BuildMediaStreamUri(string fifoPath, string streamId, bool includeChunkMs = false) =>
        includeChunkMs
            ? $"pipe://{fifoPath}?name={streamId}&sampleformat=44100:16:2&idle_threshold_ms={MediaIdleThresholdMs}&dryout_ms={MediaDryoutMs}&chunk_ms=20"
            : $"pipe://{fifoPath}?name={streamId}&sampleformat=44100:16:2&idle_threshold_ms={MediaIdleThresholdMs}&dryout_ms={MediaDryoutMs}";

    /// <summary>Builds the Snapserver pipe URI for a Spotify source stream.</summary>
    public static string BuildSpotifyStreamUri(string fifoPath, string streamId) =>
        BuildMediaStreamUri(fifoPath, streamId, includeChunkMs: true);

    /// <summary>Builds the Snapserver pipe URI for a Radio stream.</summary>
    public static string BuildRadioStreamUri(string fifoPath, string streamId) =>
        BuildMediaStreamUri(fifoPath, streamId, includeChunkMs: false);
    
    // Persistence
    public const string LibrespotCacheVolume = "librespot_cache";

    // Docker Images & Repositories
    public const string SpotifyRepository = "slaesh/librespot-server";
    public const string DefaultSpotifyNodeImage = "ghcr.io/slaesh/librespot-server:0.4.0";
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
