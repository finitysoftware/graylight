namespace Graylight.Application.Viewing;

// The Windows scale factor of the window's monitor, applied to the controls only; the picture is never scaled by it.
public readonly record struct InterfaceScale(float Factor)
{
    public static readonly InterfaceScale One = new(1f);

    // 96 DPI is 100 %.
    public static InterfaceScale FromDpi(int dpi) => new(dpi / 96f);

    // A length designed for 100 %, in whole pixels at this scale.
    public int Pixels(int designed) => (int)MathF.Round(designed * Factor, MidpointRounding.AwayFromZero);
}
