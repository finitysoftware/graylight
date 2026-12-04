using System.Buffers.Binary;

namespace Graylight.Domain.Formats;

// A JPEG is a run of segments, each a marker and, for most, a length and that many bytes. EXIF data lies in an APP1
// segment behind "Exif\0\0" and is a TIFF stream whose offsets count from its first byte.
static class JpegExif
{
    // Null when the bytes are not a JPEG, hold no EXIF data, or end before it does. Never throws. A segment's length
    // counts its own two bytes; fill bytes and the length-less TEM and RST0 to RST7 may sit between segments.
    public static MemoryStream? Find(byte[] jpeg)
    {
        if (jpeg.Length < 4 || jpeg[0] != 0xFF || jpeg[1] != 0xD8) return null;

        int position = 2;
        while (position + 4 <= jpeg.Length)
        {
            if (jpeg[position] != 0xFF) return null; // not at a segment boundary

            int marker = jpeg[position + 1];

            if (marker == 0xFF) { position++; continue; }
            if (marker is 0x01 or (>= 0xD0 and <= 0xD7)) { position += 2; continue; }

            if (marker is 0xDA or 0xD9) return null; // EXIF only comes before SOS and EOI

            int length = BinaryPrimitives.ReadUInt16BigEndian(jpeg.AsSpan(position + 2));
            if (length < 2 || position + 2 + length > jpeg.Length) return null;

            if (marker == 0xE1) // APP1, which holds EXIF and also XMP
            {
                int payload = position + 4;
                int payloadLength = length - 2;

                if (payloadLength > 6 && jpeg.AsSpan(payload, 6).SequenceEqual("Exif\0\0"u8))
                    return new MemoryStream(jpeg, payload + 6, payloadLength - 6, writable: false);
            }

            position += 2 + length;
        }
        return null;
    }
}
