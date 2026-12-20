using System;
using System.Numerics;
using Raylib_cs;

public class Button
{
    public Rectangle Bounds { get; set; }
    public string Text { get; set; }
    public bool IsEnabled { get; set; } = true;

    // Dark Mode Theme Colors
    public Color NormalColor { get; set; } = new Color(45, 45, 48, 255);
    public Color HoverColor { get; set; } = new Color(62, 62, 66, 255);
    public Color PressedColor { get; set; } = new Color(0, 122, 204, 255);
    public Color DisabledColor { get; set; } = new Color(35, 35, 38, 255);
    public Color BorderColor { get; set; } = new Color(80, 80, 85, 255);
    public Color TextColor { get; set; } = new Color(220, 220, 220, 255);
    public Color DisabledTextColor { get; set; } = new Color(110, 110, 115, 255);

    public event Action? OnClick;

    private bool _isHovered;
    private bool _isPressed;
    private bool _wasClickedThisFrame;

    public Button(Rectangle bounds, string text)
    {
        Bounds = bounds;
        Text = text;
    }

    public void Update()
    {
        _wasClickedThisFrame = false;

        if (!IsEnabled)
        {
            _isHovered = false;
            _isPressed = false;
            return;
        }

        Vector2 mousePos = Raylib.GetMousePosition();
        _isHovered = Raylib.CheckCollisionPointRec(mousePos, Bounds);

        if (_isHovered && Raylib.IsMouseButtonPressed(MouseButton.Left))
        {
            _isPressed = true;
        }

        if (_isPressed && Raylib.IsMouseButtonReleased(MouseButton.Left))
        {
            _isPressed = false;
            if (_isHovered)
            {
                _wasClickedThisFrame = true;
                OnClick?.Invoke();
            }
        }
    }

    public bool IsClicked() => _wasClickedThisFrame;

    public void Draw()
    {
        Color bg = !IsEnabled ? DisabledColor :
                   _isPressed ? PressedColor :
                   _isHovered ? HoverColor : NormalColor;

        Color fg = IsEnabled ? TextColor : DisabledTextColor;

        // Rounded dark button fill & border
        Raylib.DrawRectangleRounded(Bounds, 0.2f, 6, bg);
        Raylib.DrawRectangleRoundedLinesEx(Bounds, 0.2f, 6, 1.5f, _isHovered && IsEnabled ? PressedColor : BorderColor);

        // Center text horizontally and vertically
        int textWidth = Raylib.MeasureText(Text, Theme.FontSize);
        int textX = (int)(Bounds.X + (Bounds.Width - textWidth) / 2f);
        int textY = (int)(Bounds.Y + (Bounds.Height - Theme.FontSize) / 2f);

        Raylib.DrawText(Text, textX, textY, Theme.FontSize, fg);
    }
}
