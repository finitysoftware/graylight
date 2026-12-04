using Vortice.Direct3D12;

namespace Graylight.Desktop.Graphics;

sealed record PreparedMonitor(ID3D12PipelineState State, ID3D12Resource Constants);
