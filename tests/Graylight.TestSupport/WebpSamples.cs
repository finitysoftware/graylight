namespace Graylight.TestSupport;

// Tiny lossless WebP files as base64, so that the pixels a decoder returns can be compared exactly.
public static class WebpSamples
{
    public const string Still = // 2×2. RGBA rows: red, green / blue, (10, 20, 30, alpha 128).
        "UklGRjYAAABXRUJQVlA4TCoAAAAvAUAAEB8gECB48L9qQ0iQ0P2/V4EAwYj/SwKCouuWC/zkqMINGCL6HwI=";

    public const string Wide = "UklGRh4AAABXRUJQVlA4TBEAAAAvB8AAAAdQqKIUr/+BiOh/AAA="; // 8×4, opaque RGB (40, 80, 120).

    public const string Animated = // 2×2: opaque red for 50 ms, then opaque blue for 70 ms.
        "UklGRoQAAABXRUJQVlA4WAoAAAACAAAAAQAAAQAAQU5JTQYAAAAAAAAAAABBTk1GKAAAAAAAAAAAAAEAAAEAADIAAAJW" +
        "UDhMDwAAAC8BQAAABxD9j/4HIqL/AQBBTk1GKAAAAAAAAAAAAAEAAAEAAEYAAABWUDhMDwAAAC8BQAAABxDR//4HIqL/" +
        "AQA=";

    // A profile needs the extended form: a VP8X chunk (feature flags, canvas size minus one), the profile in an ICCP
    // chunk, then the plain file's picture chunk as it was.
    public static byte[] WithProfile(byte[] webp, int width, int height, byte[] profile)
    {
        byte[] extended =
        [
            .. "VP8X"u8, 10, 0, 0, 0,
            0x20 | 0x10, 0, 0, 0, // holds a profile, and alpha
            (byte)(width - 1), (byte)((width - 1) >> 8), 0,
            (byte)(height - 1), (byte)((height - 1) >> 8), 0,
        ];
        byte[] profileChunk =
        [
            .. "ICCP"u8, (byte)profile.Length, (byte)(profile.Length >> 8), (byte)(profile.Length >> 16), 0,
            .. profile, .. new byte[profile.Length % 2], // a chunk's data is padded to an even length
        ];
        byte[] body = [.. "WEBP"u8, .. extended, .. profileChunk, .. webp[12..]];
        return [.. "RIFF"u8, (byte)body.Length, (byte)(body.Length >> 8), (byte)(body.Length >> 16), 0, .. body];
    }

    public const string AnimatedZeroDurations = // The same two frames with both durations stored as 0 ms.
        "UklGRoQAAABXRUJQVlA4WAoAAAACAAAAAQAAAQAAQU5JTQYAAAAAAAAAAABBTk1GKAAAAAAAAAAAAAEAAAEAAAAAAAJW" +
        "UDhMDwAAAC8BQAAABxD9j/4HIqL/AQBBTk1GKAAAAAAAAAAAAAEAAAEAAAAAAABWUDhMDwAAAC8BQAAABxDR//4HIqL/" +
        "AQA=";
}
