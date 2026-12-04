namespace Graylight.Domain.Orientation;

// A RAW file states the sensor data's orientation. Most cameras store the embedded preview as the sensor saw it, but
// some turn it upright, which its shape gives away: portrait against landscape sensor data, or the reverse. Such a
// preview is shown as it is; a square one tells nothing.
public static class PreviewOrientation
{
    public static int Of(int orientation, int previewWidth, int previewHeight, int sensorWidth, int sensorHeight)
    {
        bool turnedAlready = Math.Sign(previewWidth - previewHeight) * Math.Sign(sensorWidth - sensorHeight) < 0;
        return turnedAlready ? 1 : orientation;
    }
}
