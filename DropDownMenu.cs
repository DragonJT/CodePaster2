using System;
using System.Collections.Generic;
using System.Numerics;
using Raylib_cs;

public class DropdownMenu
{
    public Button TriggerButton { get; }
    public List<string> Options { get; }
    public bool IsOpen { get; set; } = false;

    // Dark Mode Theme Colors
    public Color MenuBgColor { get; set; } = new Color(37, 37, 40, 255);
    public Color ItemHoverColor { get; set; } = new Color(0, 122, 204, 255);
    public Color BorderColor { get; set; } = new Color(80, 80, 85, 255);
    public Color TextColor { get; set; } = new Color(225, 225, 230, 255);

    public event Action<string>? OnOptionSelected;

    private int _hoveredIndex = -1;

    public DropdownMenu(Rectangle bounds, string buttonText, IEnumerable<string> options)
    {
        TriggerButton = new Button(bounds, buttonText);
        Options = new List<string>(options);

        TriggerButton.OnClick += () => IsOpen = !IsOpen;
    }

    public Rectangle GetMenuBounds()
    {
        float maxOptionWidth = TriggerButton.Bounds.Width;
        foreach (string option in Options)
        {
            float w = Raylib.MeasureText(option, Theme.FontSize) + 28f;
            if (w > maxOptionWidth) maxOptionWidth = w;
        }

        float menuHeight = Options.Count * Theme.RowHeight;
        float menuY = TriggerButton.Bounds.Y + TriggerButton.Bounds.Height + 4f;

        if (menuY + menuHeight > Raylib.GetScreenHeight() - 10f)
        {
            menuY = TriggerButton.Bounds.Y - menuHeight - 4f;
        }

        return new Rectangle(TriggerButton.Bounds.X, menuY, maxOptionWidth, menuHeight);
    }

    public void Update()
    {
        TriggerButton.Update();

        if (!IsOpen)
        {
            _hoveredIndex = -1;
            return;
        }

        Vector2 mousePos = Raylib.GetMousePosition();
        Rectangle menuBounds = GetMenuBounds();

        // Check hovered item
        _hoveredIndex = -1;
        if (Raylib.CheckCollisionPointRec(mousePos, menuBounds))
        {
            _hoveredIndex = (int)((mousePos.Y - menuBounds.Y) / Theme.RowHeight);
            _hoveredIndex = Math.Clamp(_hoveredIndex, 0, Options.Count - 1);

            if (Raylib.IsMouseButtonReleased(MouseButton.Left))
            {
                string selected = Options[_hoveredIndex];
                IsOpen = false;
                OnOptionSelected?.Invoke(selected);
            }
        }
        else if (Raylib.IsMouseButtonPressed(MouseButton.Left) &&
                 !Raylib.CheckCollisionPointRec(mousePos, TriggerButton.Bounds))
        {
            // Close when clicking outside
            IsOpen = false;
        }
    }

    public void DrawTrigger()
    {
        TriggerButton.Draw();
    }

    // Call DrawMenu() LAST in your Draw loop so the popup renders on top of all other UI
    public void DrawMenu()
    {
        if (!IsOpen || Options.Count == 0) return;

        Rectangle menuBounds = GetMenuBounds();

        // Subtle drop shadow
        Raylib.DrawRectangle(
            (int)menuBounds.X + 4,
            (int)menuBounds.Y + 4,
            (int)menuBounds.Width,
            (int)menuBounds.Height,
            new Color(0, 0, 0, 140)
        );

        // Background & Border
        Raylib.DrawRectangleRec(menuBounds, MenuBgColor);
        Raylib.DrawRectangleLinesEx(menuBounds, 1.5f, BorderColor);

        for (int i = 0; i < Options.Count; i++)
        {
            Rectangle itemRect = new Rectangle(
                menuBounds.X,
                menuBounds.Y + i * Theme.RowHeight,
                menuBounds.Width,
                Theme.RowHeight
            );

            if (i == _hoveredIndex)
            {
                Raylib.DrawRectangleRec(itemRect, ItemHoverColor);
            }

            int textY = (int)(itemRect.Y + (Theme.RowHeight - Theme.FontSize) / 2f);
            Raylib.DrawText(Options[i], (int)itemRect.X + 12, textY, Theme.FontSize, TextColor);
        }
    }
}
