using Graylight.Domain.Orientation;
using Xunit;

namespace Graylight.Domain.UnitTests.Orientation;

public sealed class PreviewOrientationTests
{
    [Theory]
    [InlineData(6400, 4800, 6000, 4000)] // both lie
    [InlineData(992, 1328, 4016, 5344)]  // both stand, as in a Mamiya ZD file
    public void Of_PreviewThatLiesTheWayTheSensorDataDoes_IsTurnedLikeIt(
        int previewWidth, int previewHeight, int sensorWidth, int sensorHeight)
    {
        Assert.Equal(6, PreviewOrientation.Of(6, previewWidth, previewHeight, sensorWidth, sensorHeight));
    }

    [Theory]
    [InlineData(332, 244, 4008, 5344)] // a Leaf Aptus file: the preview lies, the sensor data stands
    [InlineData(480, 640, 6000, 4000)]
    public void Of_PreviewAlreadyTurnedUpright_IsLeftAsItIs(
        int previewWidth, int previewHeight, int sensorWidth, int sensorHeight)
    {
        Assert.Equal(1, PreviewOrientation.Of(6, previewWidth, previewHeight, sensorWidth, sensorHeight));
    }

    [Theory]
    [InlineData(218, 218, 4096, 4096)]
    [InlineData(218, 218, 6000, 4000)]
    [InlineData(640, 480, 4096, 4096)]
    public void Of_SquarePreviewOrSensor_TellsNothingSoTheOrientationStands(
        int previewWidth, int previewHeight, int sensorWidth, int sensorHeight)
    {
        Assert.Equal(8, PreviewOrientation.Of(8, previewWidth, previewHeight, sensorWidth, sensorHeight));
    }
}
