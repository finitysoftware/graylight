namespace Graylight.Domain.Formats;

// A Photoshop file keeps each channel apart; the viewer wants them side by side as opaque BGRA.
public static class PsdPixels
{
    // `channels` holds each colour channel's row in file order. A 16-bit sample is big-endian and shown by its high
    // byte. CMYK inks are stored inverted (255 for none), so each is the share of its colour left and black scales all
    // three; no press profile is applied, so the colours are approximate.
    public static void WriteBgraRow(PsdLayout layout, ReadOnlySpan<byte> channels, Span<byte> bgra)
    {
        int rowBytes = layout.Width * layout.BytesPerSample;
        for (int x = 0; x < layout.Width; x++)
        {
            int sample = x * layout.BytesPerSample;
            byte red, green, blue;
            switch (layout.Colour)
            {
                case PsdColour.Grayscale:
                    red = green = blue = channels[sample];
                    break;

                case PsdColour.Rgb:
                    red = channels[sample];
                    green = channels[rowBytes + sample];
                    blue = channels[rowBytes * 2 + sample];
                    break;

                default:
                    int black = channels[rowBytes * 3 + sample];
                    red = Scale(channels[sample], black);
                    green = Scale(channels[rowBytes + sample], black);
                    blue = Scale(channels[rowBytes * 2 + sample], black);
                    break;
            }

            bgra[x * 4] = blue;
            bgra[x * 4 + 1] = green;
            bgra[x * 4 + 2] = red;
            bgra[x * 4 + 3] = 255;
        }
    }

    // value · share / 255, to the nearest whole number.
    static byte Scale(int value, int share) => (byte)((value * share + 127) / 255);
}
