using Raylib_cs;

public static class Theme
{
    public static int FontSize { get; set; } = 30;
    public static float RowHeight => FontSize + 16f;

    // Dark Mode Palette
    public static Color WindowBg { get; } = new Color(20, 20, 22, 255);
    public static Color SurfaceBg { get; } = new Color(30, 30, 30, 255);
    public static Color ControlBg { get; } = new Color(45, 45, 48, 255);
    public static Color ControlHover { get; } = new Color(62, 62, 66, 255);
    public static Color Accent { get; } = new Color(0, 122, 204, 255);
    public static Color AccentHover { get; } = new Color(28, 151, 234, 255);
    public static Color Border { get; } = new Color(80, 80, 85, 255);
    public static Color TextPrimary { get; } = new Color(220, 220, 225, 255);
    public static Color TextMuted { get; } = new Color(180, 180, 185, 255);
}
