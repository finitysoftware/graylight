using Vortice.WIC;

namespace Graylight.Infrastructure.Decoding;

// Which optional WIC codecs are installed, each probed once on first use.
static class WicCodecs
{
    static readonly Guid ContainerWebp = new("e094b0e2-67f2-45b3-b0ea-115337ca7cf3"); // Container format GUIDs from wincodec.h.
    static readonly Guid ContainerHeif = new("e1e62521-6787-405b-a339-500715b5763f");

    const string SmallestAvif = // 16 × 16 pixels of one colour, the smallest AVIF the AV1 codec for WIC decodes.
        "AAAAIGZ0eXBhdmlmAAAAAGF2aWZtaWYxbWlhZk1BMUIAAADrbWV0YQAAAAAAAAAhaGRscgAAAAAAAAAAcGljdAAAAAAA" +
        "AAAAAAAAAAAAAAAOcGl0bQAAAAAAAQAAAB5pbG9jAAAAAEQAAAEAAQAAAAEAAAETAAAAKQAAAChpaW5mAAAAAAABAAAA" +
        "GmluZmUCAAAAAAEAAGF2MDFDb2xvcgAAAABqaXBycAAAAEtpcGNvAAAAFGlzcGUAAAAAAAAAEAAAABAAAAAQcGl4aQAA" +
        "AAADCAgIAAAADGF2MUOBAAwAAAAAE2NvbHJuY2x4AAEADQAGgAAAABdpcG1hAAAAAAAAAAEAAQQBAoMEAAAAMW1kYXQS" +
        "AAoJGAz/2iAhoNCAMhoXh4eGIYSSSSZQAAAAOtb10MSaHZM/nO/8xA==";

    public static bool HasWebp { get; } = CanDecodeContainer(ContainerWebp);
    public static bool HasHeif { get; } = CanDecodeContainer(ContainerHeif); // HEVC-coded .heic also needs the HEVC codec.
    public static bool HasJpegXl { get; } = CanDecodeContainer(ContainerFormatGuids.JpegXL);
    public static bool HasAvif { get; } = CanDecode(Convert.FromBase64String(SmallestAvif)); // AV1 is a separate codec, so one is decoded.

    static bool CanDecode(byte[] file)
    {
        try
        {
            WicDecoder.DecodeToBgra(file);
            return true;
        }
        catch
        {
            return false;
        }
    }

    static bool CanDecodeContainer(Guid containerFormat)
    {
        try
        {
            using var factory = new IWICImagingFactory();
            using var decoder = factory.CreateDecoder(containerFormat);
            return decoder is not null;
        }
        catch
        {
            return false; // no decoder is registered for this container
        }
    }
}
