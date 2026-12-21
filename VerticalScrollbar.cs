using System;
using System.Collections.Generic;
using System.Numerics;
using Raylib_cs;

public struct ScrollbarMarker
{
    public float NormalizedPosition; // 0.0 to 1.0 along content height
    public Color Color;
}

public class VerticalScrollbar
{
    public const int DefaultWidth = 18;

    private bool _isDragging = false;
    private float _dragGrabOffsetY = 0f;

    public Color TrackColor { get; set; } = new Color(32, 32, 36, 255);
    public Color ThumbColor { get; set; } = new Color(90, 90, 98, 255);
    public Color ThumbHoverColor { get; set; } = new Color(125, 125, 135, 255);
    public Color ThumbDragColor { get; set; } = Theme.Accent;

    public bool IsDragging => _isDragging;

    /// <summary>
    /// Updates mouse drag/click behavior on the scrollbar track and returns the updated scrollY.
    /// </summary>
    public float Update(Rectangle trackBounds, float currentScrollY, float contentHeight, float viewportHeight)
    {
        if (contentHeight <= viewportHeight)
        {
            _isDragging = false;
            return 0f;
        }

        float maxScroll = contentHeight - viewportHeight;
        currentScrollY = Math.Clamp(currentScrollY, 0f, maxScroll);

        Rectangle thumbRect = GetThumbRect(trackBounds, currentScrollY, contentHeight, viewportHeight);
        Vector2 mousePos = Raylib.GetMousePosition();

        if (Raylib.IsMouseButtonPressed(MouseButton.Left))
        {
            if (Raylib.CheckCollisionPointRec(mousePos, thumbRect))
            {
                _isDragging = true;
                _dragGrabOffsetY = mousePos.Y - thumbRect.Y;
            }
            else if (Raylib.CheckCollisionPointRec(mousePos, trackBounds))
            {
                // Click anywhere on track jumps thumb center to mouse Y and starts dragging
                _isDragging = true;
                _dragGrabOffsetY = thumbRect.Height / 2f;
            }
        }

        if (_isDragging)
        {
            if (Raylib.IsMouseButtonDown(MouseButton.Left))
            {
                float scrollableTrackH = trackBounds.Height - thumbRect.Height;
                if (scrollableTrackH > 0f)
                {
                    float newThumbY = Math.Clamp(mousePos.Y - _dragGrabOffsetY, trackBounds.Y, trackBounds.Y + scrollableTrackH);
                    float ratio = (newThumbY - trackBounds.Y) / scrollableTrackH;
                    currentScrollY = ratio * maxScroll;
                }
            }
            else
            {
                _isDragging = false;
            }
        }

        return Math.Clamp(currentScrollY, 0f, maxScroll);
    }

    public void Draw(
        Rectangle trackBounds,
        float currentScrollY,
        float contentHeight,
        float viewportHeight,
        IEnumerable<ScrollbarMarker>? markers = null)
    {
        if (contentHeight <= viewportHeight) return;

        // 1. Track Background
        Raylib.DrawRectangleRec(trackBounds, TrackColor);

        // 2. Optional Minimap Markers (drawn on track behind thumb)
        if (markers != null)
        {
            foreach (var marker in markers)
            {
                float markerY = trackBounds.Y + Math.Clamp(marker.NormalizedPosition, 0f, 1f) * (trackBounds.Height - 4f);
                Raylib.DrawRectangle(
                    (int)trackBounds.X + 2,
                    (int)markerY,
                    (int)trackBounds.Width - 4,
                    4,
                    marker.Color
                );
            }
        }

        // 3. Draggable Thumb
        Rectangle thumbRect = GetThumbRect(trackBounds, currentScrollY, contentHeight, viewportHeight);
        Vector2 mousePos = Raylib.GetMousePosition();
        bool isHovered = Raylib.CheckCollisionPointRec(mousePos, thumbRect);

        Color color = _isDragging
            ? ThumbDragColor
            : (isHovered ? ThumbHoverColor : ThumbColor);

        Raylib.DrawRectangleRounded(
            new Rectangle(thumbRect.X + 2, thumbRect.Y + 1, thumbRect.Width - 4, thumbRect.Height - 2),
            0.35f,
            6,
            color
        );
    }

    private static Rectangle GetThumbRect(Rectangle trackBounds, float currentScrollY, float contentHeight, float viewportHeight)
    {
        float maxScroll = Math.Max(1f, contentHeight - viewportHeight);
        float thumbH = Math.Max(32f, (viewportHeight / contentHeight) * trackBounds.Height);
        float ratio = Math.Clamp(currentScrollY / maxScroll, 0f, 1f);
        float thumbY = trackBounds.Y + ratio * (trackBounds.Height - thumbH);

        return new Rectangle(trackBounds.X, thumbY, trackBounds.Width, thumbH);
    }
}
