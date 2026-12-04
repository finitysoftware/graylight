using Vortice.Direct3D12;

namespace Graylight.Desktop.Thumbnails;

// A thumbnail on the GPU, with the pixels it was made from, which the loading placeholder blurs. The node is its place
// in the cache's order of use, kept here so moving it to the front needs no search.
sealed record CachedThumbnail(ID3D12Resource Texture, int SrvSlot, byte[] Pixels, LinkedListNode<string> RecentNode);
