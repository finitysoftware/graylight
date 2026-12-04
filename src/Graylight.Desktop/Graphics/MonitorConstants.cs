using Graylight.Domain.Colour;
using Vortice.Direct3D12;

namespace Graylight.Desktop.Graphics;

// The MonitorCB constant buffer in Shaders.
static class MonitorConstants
{
    // The three rows of the mix, then one value per curve step, each padded to four floats as the cbuffer lays them
    // out.
    public static ID3D12Resource Create(ID3D12Device device, DisplayTransform monitor)
    {
        float[] constants = new float[(3 + DisplayTransform.Steps) * 4];
        for (int row = 0; row < 3; row++)
            monitor.Mix.AsSpan(row * 3, 3).CopyTo(constants.AsSpan(row * 4));
        for (int step = 0; step < DisplayTransform.Steps; step++)
            monitor.Stored.AsSpan(step * 3, 3).CopyTo(constants.AsSpan((3 + step) * 4));

        return UploadHeap.CreateFilled<float>(device, constants);
    }
}
