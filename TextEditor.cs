using System;
using System.Numerics;
using System.Text;
using Raylib_cs;

public class TextEditor
{
    protected string _text = "";
    protected int _cursorIndex = 0;
    protected int _selectionAnchor = 0;
    private bool _isDraggingSelection = false;

    private float _blinkTimer = 0f;
    protected bool _showCursor = true;
    private float _keyRepeatTimer = 0f;
    private KeyboardKey _heldKey = KeyboardKey.Null;

    // Scroll state
    protected Vector2 _scrollOffset = Vector2.Zero;
    protected const int ScrollbarThickness = VerticalScrollbar.DefaultWidth;
    private readonly VerticalScrollbar _vScrollbar = new();

    public Rectangle Bounds { get; set; }
    public int Padding { get; set; } = 10;
    public bool IsFocused { get; set; } = true;
    public bool IsReadOnly { get; set; } = false;

    // Dark Mode Theme Colors
    public Color BackgroundColor { get; set; } = Theme.SurfaceBg;
    public Color FocusedBorderColor { get; set; } = Theme.Accent;
    public Color UnfocusedBorderColor { get; set; } = new Color(62, 62, 66, 255);
    public Color TextColor { get; set; } = new Color(212, 212, 212, 255);
    public Color CursorColor { get; set; } = new Color(220, 220, 220, 255);
    public Color SelectionColor { get; set; } = new Color(38, 79, 120, 255);

    public string Text
    {
        get => _text;
        set
        {
            _text = (value ?? "").Replace("\r\n", "\n").Replace("\r", "\n");
            _cursorIndex = Math.Clamp(_cursorIndex, 0, _text.Length);
            _selectionAnchor = _cursorIndex;
        }
    }

    protected bool HasSelection => _cursorIndex != _selectionAnchor;
    protected int SelectionStart => Math.Min(_cursorIndex, _selectionAnchor);
    protected int SelectionEnd => Math.Max(_cursorIndex, _selectionAnchor);

    protected float ViewWidth => Bounds.Width - Padding * 2 - ScrollbarThickness;
    protected float ViewHeight => Bounds.Height - Padding * 2;

    public TextEditor(Rectangle bounds)
    {
        Bounds = bounds;
    }

    public void Resize(Rectangle newBounds)
    {
        Bounds = newBounds;
        ClampScroll();
    }

    private Rectangle GetScrollbarTrackBounds()
    {
        return new Rectangle(
            Bounds.X + Bounds.Width - ScrollbarThickness - 2,
            Bounds.Y + 2,
            ScrollbarThickness,
            Bounds.Height - 4
        );
    }

    public void Update()
    {
        Vector2 mousePos = Raylib.GetMousePosition();
        bool isHovered = Raylib.CheckCollisionPointRec(mousePos, Bounds);
        bool isShiftDown = Raylib.IsKeyDown(KeyboardKey.LeftShift) || Raylib.IsKeyDown(KeyboardKey.RightShift);

        string[] lines = _text.Split('\n');
        float contentHeight = lines.Length * Theme.RowHeight;
        Rectangle trackBounds = GetScrollbarTrackBounds();
        bool isOverScrollbar = contentHeight > ViewHeight && Raylib.CheckCollisionPointRec(mousePos, trackBounds);

        // 1. Update Thick Draggable Vertical Scrollbar
        _scrollOffset.Y = _vScrollbar.Update(trackBounds, _scrollOffset.Y, contentHeight, ViewHeight);

        // 2. Start mouse text selection / focus (skip if clicking/dragging the scrollbar)
        if (Raylib.IsMouseButtonPressed(MouseButton.Left))
        {
            IsFocused = isHovered;
            if (IsFocused && !isOverScrollbar && !_vScrollbar.IsDragging)
            {
                int clickedIndex = GetCharIndexFromMouse(mousePos);
                _cursorIndex = clickedIndex;
                if (!isShiftDown)
                {
                    _selectionAnchor = clickedIndex;
                }
                _isDraggingSelection = true;
                EnsureCursorVisible();
                ResetBlink();
            }
        }

        // 3. Update selection while dragging mouse
        if (_isDraggingSelection)
        {
            if (Raylib.IsMouseButtonDown(MouseButton.Left))
            {
                _cursorIndex = GetCharIndexFromMouse(mousePos);
                EnsureCursorVisible();
                ResetBlink();
            }
            else
            {
                _isDraggingSelection = false;
            }
        }

        // 4. Mouse wheel scrolling when hovering
        if (isHovered && !_vScrollbar.IsDragging)
        {
            float wheel = Raylib.GetMouseWheelMove();
            if (wheel != 0)
            {
                if (isShiftDown)
                    _scrollOffset.X -= wheel * 30f;
                else
                    _scrollOffset.Y -= wheel * Theme.RowHeight * 2f;

                ClampScroll();
            }
        }

        if (!IsFocused) return;

        // Cursor blinking
        _blinkTimer += Raylib.GetFrameTime();
        if (_blinkTimer >= 0.5f)
        {
            _showCursor = !_showCursor;
            _blinkTimer = 0f;
        }

        // Modifier keys (Ctrl on Windows/Linux, Super/Cmd on macOS)
        bool isCtrlDown = Raylib.IsKeyDown(KeyboardKey.LeftControl) ||
                          Raylib.IsKeyDown(KeyboardKey.RightControl) ||
                          Raylib.IsKeyDown(KeyboardKey.LeftSuper) ||
                          Raylib.IsKeyDown(KeyboardKey.RightSuper);

        // Select All (Ctrl+A) - allowed in read-only mode
        if (isCtrlDown && Raylib.IsKeyPressed(KeyboardKey.A))
        {
            _selectionAnchor = 0;
            _cursorIndex = _text.Length;
            ResetBlink();
        }

        // Copy (Ctrl+C) - allowed in read-only mode
        if (isCtrlDown && Raylib.IsKeyPressed(KeyboardKey.C))
        {
            CopySelectionToClipboard();
        }

        // Editing actions (blocked when IsReadOnly is true)
        if (!IsReadOnly)
        {
            // Cut (Ctrl+X)
            if (isCtrlDown && Raylib.IsKeyPressed(KeyboardKey.X))
            {
                if (HasSelection)
                {
                    CopySelectionToClipboard();
                    DeleteSelection();
                    EnsureCursorVisible();
                    ResetBlink();
                }
            }

            // Paste (Ctrl+V)
            if (isCtrlDown && Raylib.IsKeyPressed(KeyboardKey.V))
            {
                PasteFromClipboard();
            }

            // Printable character input
            int key = Raylib.GetCharPressed();
            while (key > 0)
            {
                if (!isCtrlDown && key >= 32 && key <= 126)
                {
                    if (HasSelection) DeleteSelection();
                    _text = _text.Insert(_cursorIndex, ((char)key).ToString());
                    _cursorIndex++;
                    _selectionAnchor = _cursorIndex;
                    EnsureCursorVisible();
                    ResetBlink();
                }
                key = Raylib.GetCharPressed();
            }

            // Backspace
            HandleRepeatableKey(KeyboardKey.Backspace, () =>
            {
                if (HasSelection)
                {
                    DeleteSelection();
                }
                else if (_cursorIndex > 0)
                {
                    _text = _text.Remove(_cursorIndex - 1, 1);
                    _cursorIndex--;
                    _selectionAnchor = _cursorIndex;
                }
                EnsureCursorVisible();
                ResetBlink();
            });

            // Delete
            HandleRepeatableKey(KeyboardKey.Delete, () =>
            {
                if (HasSelection)
                {
                    DeleteSelection();
                }
                else if (_cursorIndex < _text.Length)
                {
                    _text = _text.Remove(_cursorIndex, 1);
                    _selectionAnchor = _cursorIndex;
                }
                EnsureCursorVisible();
                ResetBlink();
            });

            // Enter
            HandleRepeatableKey(KeyboardKey.Enter, () =>
            {
                if (HasSelection) DeleteSelection();
                _text = _text.Insert(_cursorIndex, "\n");
                _cursorIndex++;
                _selectionAnchor = _cursorIndex;
                EnsureCursorVisible();
                ResetBlink();
            });

            // Tab (4 spaces)
            HandleRepeatableKey(KeyboardKey.Tab, () =>
            {
                if (HasSelection) DeleteSelection();
                _text = _text.Insert(_cursorIndex, "    ");
                _cursorIndex += 4;
                _selectionAnchor = _cursorIndex;
                EnsureCursorVisible();
                ResetBlink();
            });
        }
        else
        {
            // Drain character queue so typed keys don't buffer up while read-only
            while (Raylib.GetCharPressed() > 0) { }
        }

        // Navigation keys (allowed in read-only mode)
        HandleRepeatableKey(KeyboardKey.Left, () =>
        {
            if (!isShiftDown && HasSelection)
            {
                _cursorIndex = SelectionStart;
                _selectionAnchor = _cursorIndex;
            }
            else if (_cursorIndex > 0)
            {
                _cursorIndex--;
                if (!isShiftDown) _selectionAnchor = _cursorIndex;
            }
            EnsureCursorVisible();
            ResetBlink();
        });

        HandleRepeatableKey(KeyboardKey.Right, () =>
        {
            if (!isShiftDown && HasSelection)
            {
                _cursorIndex = SelectionEnd;
                _selectionAnchor = _cursorIndex;
            }
            else if (_cursorIndex < _text.Length)
            {
                _cursorIndex++;
                if (!isShiftDown) _selectionAnchor = _cursorIndex;
            }
            EnsureCursorVisible();
            ResetBlink();
        });

        HandleRepeatableKey(KeyboardKey.Up, () => MoveCursorVertical(-1, isShiftDown));
        HandleRepeatableKey(KeyboardKey.Down, () => MoveCursorVertical(1, isShiftDown));

        if (Raylib.IsKeyPressed(KeyboardKey.Home))
        {
            int lineStart = _text.LastIndexOf('\n', Math.Max(0, _cursorIndex - 1));
            _cursorIndex = lineStart == -1 ? 0 : lineStart + 1;
            if (!isShiftDown) _selectionAnchor = _cursorIndex;
            EnsureCursorVisible();
            ResetBlink();
        }

        if (Raylib.IsKeyPressed(KeyboardKey.End))
        {
            int lineEnd = _text.IndexOf('\n', _cursorIndex);
            _cursorIndex = lineEnd == -1 ? _text.Length : lineEnd;
            if (!isShiftDown) _selectionAnchor = _cursorIndex;
            EnsureCursorVisible();
            ResetBlink();
        }

        ClampScroll();
    }

    public virtual void Draw()
    {
        // Dark Background & Border
        Raylib.DrawRectangleRec(Bounds, BackgroundColor);
        Raylib.DrawRectangleLinesEx(Bounds, 2, IsFocused ? FocusedBorderColor : UnfocusedBorderColor);

        // Clip text to inner viewport
        Raylib.BeginScissorMode(
            (int)Bounds.X + Padding,
            (int)Bounds.Y + Padding,
            (int)ViewWidth,
            (int)ViewHeight
        );

        float startX = Bounds.X + Padding - _scrollOffset.X;
        float startY = Bounds.Y + Padding - _scrollOffset.Y;

        string[] lines = _text.Split('\n');
        int charCount = 0;
        int selStart = SelectionStart;
        int selEnd = SelectionEnd;

        for (int i = 0; i < lines.Length; i++)
        {
            float y = startY + (i * Theme.RowHeight);
            string line = lines[i];
            int lineStartIdx = charCount;
            int lineEndIdx = charCount + line.Length;

            if (y + Theme.RowHeight >= Bounds.Y && y <= Bounds.Y + Bounds.Height)
            {
                // 1. Draw Selection Highlight
                if (HasSelection && selEnd > lineStartIdx && selStart <= lineEndIdx)
                {
                    int localStart = Math.Clamp(selStart - lineStartIdx, 0, line.Length);
                    int localEnd = Math.Clamp(selEnd - lineStartIdx, 0, line.Length);

                    float highlightX = startX + Raylib.MeasureText(line.Substring(0, localStart), Theme.FontSize);
                    float highlightW = Raylib.MeasureText(line.Substring(localStart, localEnd - localStart), Theme.FontSize);

                    if (selEnd > lineEndIdx) highlightW += Theme.FontSize * 0.4f;

                    Raylib.DrawRectangle(
                        (int)highlightX,
                        (int)y - 2,
                        (int)Math.Max(2, highlightW),
                        (int)Theme.RowHeight,
                        SelectionColor
                    );
                }

                // 2. Draw Line Text
                DrawLineText(line, i, startX, y);

                // 3. Draw Blinking Cursor (hidden when IsReadOnly is true)
                if (IsFocused && !IsReadOnly && _showCursor && _cursorIndex >= lineStartIdx && _cursorIndex <= lineEndIdx)
                {
                    int indexInLine = _cursorIndex - lineStartIdx;
                    int cursorOffsetX = Raylib.MeasureText(line.Substring(0, indexInLine), Theme.FontSize);

                    Raylib.DrawLine(
                        (int)startX + cursorOffsetX + 1,
                        (int)y,
                        (int)startX + cursorOffsetX + 1,
                        (int)y + Theme.FontSize,
                        CursorColor
                    );
                }
            }

            charCount += line.Length + 1;
        }

        Raylib.EndScissorMode();

        // Thick Draggable Scrollbar
        DrawVerticalScrollbar(lines.Length);
    }

    protected virtual void DrawLineText(string line, int lineIndex, float x, float y)
    {
        Raylib.DrawText(line, (int)x, (int)y, Theme.FontSize, TextColor);
    }

    private void DeleteSelection()
    {
        if (!HasSelection) return;
        int start = SelectionStart;
        int length = SelectionEnd - start;
        _text = _text.Remove(start, length);
        _cursorIndex = start;
        _selectionAnchor = start;
    }

    private void CopySelectionToClipboard()
    {
        if (!HasSelection) return;
        string selectedText = _text.Substring(SelectionStart, SelectionEnd - SelectionStart);
        Raylib.SetClipboardText(selectedText);
    }

    private void PasteFromClipboard()
    {
        string clipboard = Raylib.GetClipboardText_();
        if (string.IsNullOrEmpty(clipboard)) return;

        clipboard = clipboard.Replace("\r\n", "\n").Replace("\r", "\n").Replace("\t", "    ");

        var sanitized = new StringBuilder(clipboard.Length);
        foreach (char c in clipboard)
        {
            if (c == '\n' || (c >= 32 && c <= 126))
                sanitized.Append(c);
        }

        string cleanText = sanitized.ToString();
        if (cleanText.Length > 0)
        {
            if (HasSelection) DeleteSelection();
            _text = _text.Insert(_cursorIndex, cleanText);
            _cursorIndex += cleanText.Length;
            _selectionAnchor = _cursorIndex;
            EnsureCursorVisible();
            ResetBlink();
        }
    }

    private void DrawVerticalScrollbar(int lineCount)
    {
        float contentHeight = lineCount * Theme.RowHeight;
        _vScrollbar.Draw(GetScrollbarTrackBounds(), _scrollOffset.Y, contentHeight, ViewHeight);
    }

    private void EnsureCursorVisible()
    {
        Vector2 cursorPos = GetCursorLocalPosition();

        if (cursorPos.Y < _scrollOffset.Y)
            _scrollOffset.Y = cursorPos.Y;
        else if (cursorPos.Y + Theme.RowHeight > _scrollOffset.Y + ViewHeight)
            _scrollOffset.Y = cursorPos.Y + Theme.RowHeight - ViewHeight;

        if (cursorPos.X < _scrollOffset.X)
            _scrollOffset.X = cursorPos.X;
        else if (cursorPos.X + 10 > _scrollOffset.X + ViewWidth)
            _scrollOffset.X = cursorPos.X + 10 - ViewWidth;

        ClampScroll();
    }

    private Vector2 GetCursorLocalPosition()
    {
        string[] lines = _text.Split('\n');
        int charCount = 0;

        for (int i = 0; i < lines.Length; i++)
        {
            if (_cursorIndex >= charCount && _cursorIndex <= charCount + lines[i].Length)
            {
                int col = _cursorIndex - charCount;
                float x = Raylib.MeasureText(lines[i].Substring(0, col), Theme.FontSize);
                float y = i * Theme.RowHeight;
                return new Vector2(x, y);
            }
            charCount += lines[i].Length + 1;
        }

        return Vector2.Zero;
    }

    private void ClampScroll()
    {
        string[] lines = _text.Split('\n');
        float maxContentWidth = 0f;
        foreach (string line in lines)
        {
            float w = Raylib.MeasureText(line, Theme.FontSize);
            if (w > maxContentWidth) maxContentWidth = w;
        }

        float contentHeight = lines.Length * Theme.RowHeight;
        float maxScrollX = Math.Max(0f, maxContentWidth - ViewWidth + 20f);
        float maxScrollY = Math.Max(0f, contentHeight - ViewHeight);

        _scrollOffset.X = Math.Clamp(_scrollOffset.X, 0f, maxScrollX);
        _scrollOffset.Y = Math.Clamp(_scrollOffset.Y, 0f, maxScrollY);
    }

    private void MoveCursorVertical(int direction, bool keepSelection)
    {
        string[] lines = _text.Split('\n');
        int charCount = 0;
        int currentLine = 0;
        int currentCol = 0;

        for (int i = 0; i < lines.Length; i++)
        {
            if (_cursorIndex >= charCount && _cursorIndex <= charCount + lines[i].Length)
            {
                currentLine = i;
                currentCol = _cursorIndex - charCount;
                break;
            }
            charCount += lines[i].Length + 1;
        }

        int targetLine = Math.Clamp(currentLine + direction, 0, lines.Length - 1);
        int targetCol = Math.Min(currentCol, lines[targetLine].Length);

        int newIndex = 0;
        for (int i = 0; i < targetLine; i++)
            newIndex += lines[i].Length + 1;

        _cursorIndex = newIndex + targetCol;
        if (!keepSelection) _selectionAnchor = _cursorIndex;

        EnsureCursorVisible();
        ResetBlink();
    }

    private void HandleRepeatableKey(KeyboardKey key, Action action)
    {
        if (Raylib.IsKeyPressed(key))
        {
            action();
            _heldKey = key;
            _keyRepeatTimer = 0.4f;
        }
        else if (_heldKey == key && Raylib.IsKeyDown(key))
        {
            _keyRepeatTimer -= Raylib.GetFrameTime();
            if (_keyRepeatTimer <= 0f)
            {
                action();
                _keyRepeatTimer = 0.04f;
            }
        }
        else if (_heldKey == key && Raylib.IsKeyReleased(key))
        {
            _heldKey = KeyboardKey.Null;
        }
    }

    private int GetCharIndexFromMouse(Vector2 mousePos)
    {
        float contentX = mousePos.X - (Bounds.X + Padding) + _scrollOffset.X;
        float contentY = mousePos.Y - (Bounds.Y + Padding) + _scrollOffset.Y;

        string[] lines = _text.Split('\n');
        int clickedLine = Math.Clamp((int)(contentY / Theme.RowHeight), 0, lines.Length - 1);

        int charOffset = 0;
        for (int i = 0; i < clickedLine; i++)
            charOffset += lines[i].Length + 1;

        string targetLine = lines[clickedLine];
        int bestCol = targetLine.Length;
        float minDistance = float.MaxValue;

        for (int col = 0; col <= targetLine.Length; col++)
        {
            float width = Raylib.MeasureText(targetLine.Substring(0, col), Theme.FontSize);
            float dist = Math.Abs(width - contentX);
            if (dist < minDistance)
            {
                minDistance = dist;
                bestCol = col;
            }
        }

        return charOffset + bestCol;
    }

    private void ResetBlink()
    {
        _showCursor = true;
        _blinkTimer = 0f;
    }
}
