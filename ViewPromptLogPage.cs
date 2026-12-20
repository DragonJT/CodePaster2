using System;
using System.Collections.Generic;
using System.Numerics;
using Raylib_cs;

public class ViewPromptLogPage : Page
{
    private class ReadOnlyBlockView
    {
        public string ActionBadge { get; set; } = "";
        public List<string> TargetBadges { get; } = new();
        public CodeEditor Editor { get; }

        public ReadOnlyBlockView(CodeBlockData data)
        {
            ActionBadge = data.ActionType;

            if (data.Context.MethodMappings != null && data.Context.MethodMappings.Count > 0)
            {
                foreach (var kvp in data.Context.MethodMappings)
                {
                    if (!string.IsNullOrWhiteSpace(kvp.Value))
                    {
                        string label = kvp.Key.Equals(kvp.Value, StringComparison.OrdinalIgnoreCase) ||
                                       kvp.Value.Contains($".{kvp.Key}()", StringComparison.OrdinalIgnoreCase)
                            ? kvp.Value
                            : $"{kvp.Key} -> {kvp.Value}";

                        TargetBadges.Add(label);
                    }
                }
            }
            else if (!string.IsNullOrWhiteSpace(data.Context.MethodName))
            {
                TargetBadges.Add($"{data.Context.ClassName}.{data.Context.MethodName}() ({data.Context.FileName})");
            }
            else if (!string.IsNullOrWhiteSpace(data.Context.ClassName) && data.ActionType != "New File")
            {
                TargetBadges.Add($"{data.Context.ClassName} ({data.Context.FileName})");
            }
            else if (!string.IsNullOrWhiteSpace(data.Context.FileName))
            {
                string path = string.IsNullOrEmpty(data.Context.Folder)
                    ? data.Context.FileName
                    : $"{data.Context.Folder}/{data.Context.FileName}";
                TargetBadges.Add(path);
            }

            Editor = new CodeEditor(new Rectangle())
            {
                Text = data.Context.Code,
                IsFocused = false,
                IsReadOnly = true
            };
        }
    }

    private readonly AppState _state;
    private readonly Button _backBtn;
    private readonly Button _undoDeleteBtn;
    private readonly TextEditor _promptViewer;
    private readonly List<ReadOnlyBlockView> _blockViews = new();

    private float _pageScrollY = 0f;
    private float _totalContentHeight = 0f;

    private float PromptLogBoxHeight => Theme.RowHeight + 12f;
    private const float CodeBoxHeight = 250f;
    private const float SectionGap = 24f;
    private const float ControlGap = 8f;
    private const float HeaderBottomGap = 14f;
    private const float HorizontalPadding = 28f;
    private const int PageScrollbarWidth = 10;

    public ViewPromptLogPage(AppState state) : base("View PromptLog")
    {
        _state = state;

        _backBtn = new Button(new Rectangle(), "<- Back")
        {
            NormalColor = Theme.ControlBg,
            HoverColor = Theme.ControlHover
        };
        _backBtn.OnClick += () => Manager.SwitchTo<UndoPage>();

        _undoDeleteBtn = new Button(new Rectangle(), "Undo This Log")
        {
            NormalColor = new Color(115, 45, 50, 255),
            HoverColor = new Color(150, 55, 60, 255)
        };
        _undoDeleteBtn.OnClick += () =>
        {
            if (_state.SelectedLogToView != null)
            {
                _state.RemovePromptLogAndRebuild(_state.SelectedLogToView);
                _state.SelectedLogToView = null;
            }
            Manager.SwitchTo<UndoPage>();
        };

        _promptViewer = new TextEditor(new Rectangle())
        {
            IsFocused = false,
            IsReadOnly = true
        };
    }

    public override void OnEnter()
    {
        _pageScrollY = 0f;
        _blockViews.Clear();

        var entry = _state.SelectedLogToView;
        if (entry == null)
        {
            _promptViewer.Text = "";
            return;
        }

        _promptViewer.Text = entry.Prompt;
        foreach (var block in entry.Blocks)
        {
            _blockViews.Add(new ReadOnlyBlockView(block));
        }
    }

    private void SetActiveViewer(TextEditor target)
    {
        _promptViewer.IsFocused = (_promptViewer == target);
        foreach (var block in _blockViews)
        {
            block.Editor.IsFocused = (block.Editor == target);
        }
    }

    private static float MeasureWidth(string text) => Raylib.MeasureText(text, Theme.FontSize) + HorizontalPadding;

    /// <summary>
    /// Computes the wrapped badge rectangles for a block and returns the bottom Y coordinate after the badge rows.
    /// </summary>
    private float LayoutBlockBadges(
        ReadOnlyBlockView block,
        float startX,
        float startY,
        float contentWidth,
        float btnHeight,
        out Rectangle actionRect,
        out List<(Rectangle Rect, string Text)> targetRects)
    {
        targetRects = new List<(Rectangle, string)>();
        float maxRight = startX + contentWidth;

        float actionW = MeasureWidth(block.ActionBadge);
        actionRect = new Rectangle(startX, startY, actionW, btnHeight);

        float cursorX = startX + actionW + ControlGap;
        float cursorY = startY;

        foreach (string badgeText in block.TargetBadges)
        {
            float w = MeasureWidth(badgeText);
            if (cursorX > startX && cursorX + w > maxRight)
            {
                cursorX = startX;
                cursorY += btnHeight + ControlGap;
            }

            targetRects.Add((new Rectangle(cursorX, cursorY, w, btnHeight), badgeText));
            cursorX += w + ControlGap;
        }

        return cursorY + btnHeight;
    }

    public override void Update(Rectangle bounds)
    {
        Vector2 mousePos = Raylib.GetMousePosition();
        float btnHeight = Theme.RowHeight;
        float promptH = PromptLogBoxHeight;

        // 1. Top Bar: [<- Back] on left, [Undo This Log] on right
        float backW = MeasureWidth(_backBtn.Text);
        _backBtn.Bounds = new Rectangle(bounds.X, bounds.Y, backW, btnHeight);
        _backBtn.Update();

        float undoW = MeasureWidth(_undoDeleteBtn.Text);
        _undoDeleteBtn.Bounds = new Rectangle(bounds.X + bounds.Width - undoW, bounds.Y, undoW, btnHeight);
        _undoDeleteBtn.Update();

        // 2. Scrollable Read-Only Content below header
        float scrollY = bounds.Y + btnHeight + HeaderBottomGap;
        float scrollH = Math.Max(100f, bounds.Height - btnHeight - HeaderBottomGap);
        Rectangle scrollBounds = new Rectangle(bounds.X, scrollY, bounds.Width, scrollH);

        bool isScrollHovered = Raylib.CheckCollisionPointRec(mousePos, scrollBounds);
        float contentWidth = scrollBounds.Width - PageScrollbarWidth - 8f;

        // Measure exact wrapped badge row heights for scroll clamping
        float measuredHeight = promptH + SectionGap;
        foreach (var block in _blockViews)
        {
            float badgeBottom = LayoutBlockBadges(block, scrollBounds.X, 0f, contentWidth, btnHeight, out _, out _);
            measuredHeight += badgeBottom + ControlGap + CodeBoxHeight + SectionGap;
        }
        _totalContentHeight = measuredHeight;

        float maxScroll = Math.Max(0f, _totalContentHeight - scrollBounds.Height);

        if (isScrollHovered)
        {
            float wheel = Raylib.GetMouseWheelMove();
            if (wheel != 0 && !IsMouseOverFocusedEditor(mousePos))
            {
                _pageScrollY -= wheel * 45f;
            }
        }
        _pageScrollY = Math.Clamp(_pageScrollY, 0f, maxScroll);

        float currentY = scrollBounds.Y - _pageScrollY;

        // Read-Only Prompt Name Box
        _promptViewer.Resize(new Rectangle(scrollBounds.X, currentY, contentWidth, promptH));
        if (IsVisibleInPage(_promptViewer.Bounds, scrollBounds))
        {
            _promptViewer.Update();
        }
        currentY += promptH + SectionGap;

        // Read-Only Code Blocks
        foreach (var block in _blockViews)
        {
            float badgeBottomY = LayoutBlockBadges(block, scrollBounds.X, currentY, contentWidth, btnHeight, out _, out _);
            currentY = badgeBottomY + ControlGap;

            block.Editor.Resize(new Rectangle(scrollBounds.X, currentY, contentWidth, CodeBoxHeight));
            if (IsVisibleInPage(block.Editor.Bounds, scrollBounds))
            {
                block.Editor.Update();
            }

            currentY += CodeBoxHeight + SectionGap;
        }

        // Click-to-focus for copying text (Ctrl+C)
        if (Raylib.IsMouseButtonPressed(MouseButton.Left) && isScrollHovered)
        {
            if (Raylib.CheckCollisionPointRec(mousePos, _promptViewer.Bounds))
            {
                SetActiveViewer(_promptViewer);
            }
            else
            {
                foreach (var block in _blockViews)
                {
                    if (Raylib.CheckCollisionPointRec(mousePos, block.Editor.Bounds))
                    {
                        SetActiveViewer(block.Editor);
                        break;
                    }
                }
            }
        }
    }

    public override void Draw(Rectangle bounds)
    {
        float btnHeight = Theme.RowHeight;
        float promptH = PromptLogBoxHeight;

        _backBtn.Draw();
        _undoDeleteBtn.Draw();

        float scrollY = bounds.Y + btnHeight + HeaderBottomGap;
        float scrollH = Math.Max(100f, bounds.Height - btnHeight - HeaderBottomGap);
        Rectangle scrollBounds = new Rectangle(bounds.X, scrollY, bounds.Width, scrollH);

        Raylib.BeginScissorMode((int)scrollBounds.X, (int)scrollBounds.Y, (int)scrollBounds.Width, (int)scrollBounds.Height);

        float contentWidth = scrollBounds.Width - PageScrollbarWidth - 8f;
        float currentY = scrollBounds.Y - _pageScrollY;

        if (IsVisibleInPage(_promptViewer.Bounds, scrollBounds))
        {
            _promptViewer.Draw();
            Raylib.BeginScissorMode((int)scrollBounds.X, (int)scrollBounds.Y, (int)scrollBounds.Width, (int)scrollBounds.Height);
        }
        currentY += promptH + SectionGap;

        foreach (var block in _blockViews)
        {
            float badgeBottomY = LayoutBlockBadges(
                block,
                scrollBounds.X,
                currentY,
                contentWidth,
                btnHeight,
                out Rectangle actionRect,
                out var targetRects
            );

            // Draw Action Badge
            if (IsVisibleInPage(actionRect, scrollBounds))
            {
                Raylib.DrawRectangleRounded(actionRect, 0.2f, 6, new Color(35, 65, 62, 255));
                Raylib.DrawRectangleRoundedLinesEx(actionRect, 0.2f, 6, 1.5f, Theme.Border);
                int textY = (int)(actionRect.Y + (btnHeight - Theme.FontSize) / 2f);
                Raylib.DrawText(block.ActionBadge, (int)actionRect.X + 14, textY, Theme.FontSize, new Color(110, 225, 200, 255));
            }

            // Draw Target Pill Badges (supports 1 or multiple replaced methods)
            foreach (var (targetRect, badgeText) in targetRects)
            {
                if (!IsVisibleInPage(targetRect, scrollBounds)) continue;

                Raylib.DrawRectangleRounded(targetRect, 0.2f, 6, Theme.ControlBg);
                Raylib.DrawRectangleRoundedLinesEx(targetRect, 0.2f, 6, 1.5f, Theme.Border);
                int textY = (int)(targetRect.Y + (btnHeight - Theme.FontSize) / 2f);
                Raylib.DrawText(badgeText, (int)targetRect.X + 14, textY, Theme.FontSize, Theme.TextPrimary);
            }

            currentY = badgeBottomY + ControlGap;

            if (IsVisibleInPage(block.Editor.Bounds, scrollBounds))
            {
                block.Editor.Draw();
                Raylib.BeginScissorMode((int)scrollBounds.X, (int)scrollBounds.Y, (int)scrollBounds.Width, (int)scrollBounds.Height);
            }

            currentY += CodeBoxHeight + SectionGap;
        }

        Raylib.EndScissorMode();

        // Scrollbar
        if (_totalContentHeight > scrollBounds.Height)
        {
            float trackX = scrollBounds.X + scrollBounds.Width - PageScrollbarWidth;
            float trackY = scrollBounds.Y;
            float trackH = scrollBounds.Height;

            Raylib.DrawRectangle((int)trackX, (int)trackY, PageScrollbarWidth, (int)trackH, new Color(32, 32, 35, 255));

            float thumbH = Math.Max(30f, (scrollBounds.Height / _totalContentHeight) * trackH);
            float maxScroll = _totalContentHeight - scrollBounds.Height;
            float ratio = Math.Clamp(_pageScrollY / maxScroll, 0f, 1f);
            float thumbY = trackY + ratio * (trackH - thumbH);

            Raylib.DrawRectangle((int)trackX, (int)thumbY, PageScrollbarWidth, (int)thumbH, new Color(95, 95, 100, 255));
        }
    }

    private bool IsMouseOverFocusedEditor(Vector2 mousePos)
    {
        if (_promptViewer.IsFocused && Raylib.CheckCollisionPointRec(mousePos, _promptViewer.Bounds))
            return true;

        foreach (var block in _blockViews)
        {
            if (block.Editor.IsFocused && Raylib.CheckCollisionPointRec(mousePos, block.Editor.Bounds))
                return true;
        }

        return false;
    }

    private static bool IsVisibleInPage(Rectangle item, Rectangle pageBounds)
    {
        return item.Y + item.Height >= pageBounds.Y && item.Y <= pageBounds.Y + pageBounds.Height;
    }
}
