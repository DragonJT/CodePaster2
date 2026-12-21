using System;
using System.Collections.Generic;
using System.Linq;
using Raylib_cs;
using System.Numerics;

public class DiffPage : Page
{
    private enum DiffLineKind
    {
        Unchanged,
        Added,
        Removed
    }

    private class DiffLine
    {
        public DiffLineKind Kind { get; set; }
        public string Text { get; set; } = "";
    }

    private readonly AppState _state;
    private readonly Button _backBtn;
    private readonly Button _runBtn;
    private readonly Button _continueBtn;
    private readonly List<Button> _fileTabButtons = new();
    private readonly List<DiffLine> _currentLines = new();
    private readonly List<ScrollbarMarker> _diffMarkers = new();
    private readonly VerticalScrollbar _scrollbar = new();

    private int _selectedDiffIndex = 0;
    private float _scrollY = 0f;
    private float _scrollX = 0f;

    private const float ControlGap = 8f;
    private const float HeaderBottomGap = 14f;
    private const int ScrollbarWidth = VerticalScrollbar.DefaultWidth;

    private readonly Color _addedBg = new Color(28, 68, 42, 255);
    private readonly Color _addedText = new Color(135, 235, 160, 255);
    private readonly Color _addedMarker = new Color(65, 210, 105, 255);

    private readonly Color _removedBg = new Color(75, 30, 34, 255);
    private readonly Color _removedText = new Color(245, 130, 130, 255);
    private readonly Color _removedMarker = new Color(235, 75, 80, 255);

    private readonly Color _unchangedText = new Color(195, 195, 200, 255);

    public DiffPage(AppState state) : base("Diff View")
    {
        _state = state;

        _backBtn = new Button(new Rectangle(), "<- Back")
        {
            NormalColor = Theme.ControlBg,
            HoverColor = Theme.ControlHover
        };
        _backBtn.OnClick += () =>
        {
            _state.RollbackLastLogToDraft();
            Manager.SwitchTo<PromptLogPage>();
        };

        _runBtn = new Button(new Rectangle(), "Run")
        {
            NormalColor = new Color(36, 98, 58, 255),
            HoverColor = new Color(46, 128, 75, 255)
        };
        _runBtn.OnClick += () => Manager.SwitchTo<RunGamePage>();

        _continueBtn = new Button(new Rectangle(), "Continue ->")
        {
            NormalColor = Theme.Accent,
            HoverColor = Theme.AccentHover
        };
        _continueBtn.OnClick += () => Manager.SwitchTo<ProjectViewPage>();
    }

    public override void OnEnter()
    {
        _selectedDiffIndex = 0;
        _scrollY = 0f;
        _scrollX = 0f;
        RebuildFileTabs();
        SelectDiff(0);
    }

    private void RebuildFileTabs()
    {
        _fileTabButtons.Clear();

        for (int i = 0; i < _state.LastDiffs.Count; i++)
        {
            int idx = i;
            var diff = _state.LastDiffs[i];
            string label = diff.IsNewFile ? $"+ {diff.FullPath}" : $"~ {diff.FullPath}";

            var btn = new Button(new Rectangle(), label);
            btn.OnClick += () => SelectDiff(idx);
            _fileTabButtons.Add(btn);
        }
    }

    private void SelectDiff(int index)
    {
        _selectedDiffIndex = index;
        _scrollY = 0f;
        _scrollX = 0f;
        _currentLines.Clear();
        _diffMarkers.Clear();

        for (int i = 0; i < _fileTabButtons.Count; i++)
        {
            bool active = (i == _selectedDiffIndex);
            _fileTabButtons[i].NormalColor = active ? Theme.Accent : Theme.ControlBg;
            _fileTabButtons[i].HoverColor = active ? Theme.AccentHover : Theme.ControlHover;
        }

        if (_state.LastDiffs.Count == 0 || index < 0 || index >= _state.LastDiffs.Count)
        {
            _currentLines.Add(new DiffLine { Kind = DiffLineKind.Unchanged, Text = "No file changes detected." });
            return;
        }

        var entry = _state.LastDiffs[index];
        if (entry.IsNewFile)
        {
            foreach (string line in entry.NewCode.Split('\n'))
            {
                _currentLines.Add(new DiffLine { Kind = DiffLineKind.Added, Text = line });
            }
        }
        else
        {
            _currentLines.AddRange(ComputeLineDiff(entry.OldCode, entry.NewCode));
        }

        if (_currentLines.Count > 0)
        {
            for (int i = 0; i < _currentLines.Count; i++)
            {
                var kind = _currentLines[i].Kind;
                if (kind == DiffLineKind.Unchanged) continue;

                _diffMarkers.Add(new ScrollbarMarker
                {
                    NormalizedPosition = (float)i / _currentLines.Count,
                    Color = kind == DiffLineKind.Added ? _addedMarker : _removedMarker
                });
            }
        }
    }

    private static List<DiffLine> ComputeLineDiff(string oldText, string newText)
    {
        string[] oldLines = oldText.Replace("\r\n", "\n").Split('\n');
        string[] newLines = newText.Replace("\r\n", "\n").Split('\n');

        int m = oldLines.Length;
        int n = newLines.Length;
        int[,] dp = new int[m + 1, n + 1];

        for (int i = m - 1; i >= 0; i--)
        {
            for (int j = n - 1; j >= 0; j--)
            {
                if (oldLines[i] == newLines[j])
                    dp[i, j] = 1 + dp[i + 1, j + 1];
                else
                    dp[i, j] = Math.Max(dp[i + 1, j], dp[i, j + 1]);
            }
        }

        var result = new List<DiffLine>();
        int x = 0, y = 0;

        while (x < m && y < n)
        {
            if (oldLines[x] == newLines[y])
            {
                result.Add(new DiffLine { Kind = DiffLineKind.Unchanged, Text = oldLines[x] });
                x++;
                y++;
            }
            else if (dp[x + 1, y] >= dp[x, y + 1])
            {
                result.Add(new DiffLine { Kind = DiffLineKind.Removed, Text = oldLines[x] });
                x++;
            }
            else
            {
                result.Add(new DiffLine { Kind = DiffLineKind.Added, Text = newLines[y] });
                y++;
            }
        }

        while (x < m)
            result.Add(new DiffLine { Kind = DiffLineKind.Removed, Text = oldLines[x++] });

        while (y < n)
            result.Add(new DiffLine { Kind = DiffLineKind.Added, Text = newLines[y++] });

        return result;
    }

    private static float MeasureBtn(string text) => Raylib.MeasureText(text, Theme.FontSize) + 28f;

    private Rectangle GetTrackBounds(Rectangle diffBounds)
    {
        return new Rectangle(
            diffBounds.X + diffBounds.Width - ScrollbarWidth - 2,
            diffBounds.Y + 2,
            ScrollbarWidth,
            diffBounds.Height - 4
        );
    }

    public override void Update(Rectangle bounds)
    {
        Vector2 mousePos = Raylib.GetMousePosition();
        float btnH = Theme.RowHeight;
        float rowH = Theme.RowHeight;

        // 1. Top Header Bar: [<- Back] on left; [Run] [Continue ->] on right
        float backW = MeasureBtn(_backBtn.Text);
        _backBtn.Bounds = new Rectangle(bounds.X, bounds.Y, backW, btnH);
        _backBtn.Update();

        float contW = MeasureBtn(_continueBtn.Text);
        float runW = MeasureBtn(_runBtn.Text);

        float contX = bounds.X + bounds.Width - contW;
        float runX = contX - ControlGap - runW;

        _runBtn.Bounds = new Rectangle(runX, bounds.Y, runW, btnH);
        _continueBtn.Bounds = new Rectangle(contX, bounds.Y, contW, btnH);

        _runBtn.Update();
        _continueBtn.Update();

        // 2. File Tabs Row below header
        float tabsY = bounds.Y + btnH + HeaderBottomGap;
        float cursorX = bounds.X;
        float cursorY = tabsY;

        for (int i = 0; i < _fileTabButtons.Count; i++)
        {
            float w = MeasureBtn(_fileTabButtons[i].Text);
            if (cursorX > bounds.X && cursorX + w > bounds.X + bounds.Width)
            {
                cursorX = bounds.X;
                cursorY += btnH + ControlGap;
            }

            _fileTabButtons[i].Bounds = new Rectangle(cursorX, cursorY, w, btnH);
            _fileTabButtons[i].Update();
            cursorX += w + ControlGap;
        }

        float diffBoxY = (_fileTabButtons.Count > 0 ? cursorY + btnH + ControlGap : tabsY);
        float diffBoxH = Math.Max(100f, bounds.Y + bounds.Height - diffBoxY);
        Rectangle diffBounds = new Rectangle(bounds.X, diffBoxY, bounds.Width, diffBoxH);

        // 3. Update Thick Draggable Vertical Scrollbar + Mouse Wheel
        float totalHeight = _currentLines.Count * rowH;
        float viewportHeight = diffBounds.Height - 16f;
        Rectangle trackBounds = GetTrackBounds(diffBounds);

        _scrollY = _scrollbar.Update(trackBounds, _scrollY, totalHeight, viewportHeight);

        if (!_scrollbar.IsDragging && Raylib.CheckCollisionPointRec(mousePos, diffBounds))
        {
            float wheel = Raylib.GetMouseWheelMove();
            if (wheel != 0)
            {
                bool isShift = Raylib.IsKeyDown(KeyboardKey.LeftShift) || Raylib.IsKeyDown(KeyboardKey.RightShift);
                if (isShift)
                    _scrollX = Math.Max(0f, _scrollX - wheel * 35f);
                else
                    _scrollY = Math.Clamp(_scrollY - wheel * rowH * 2f, 0f, Math.Max(0f, totalHeight - viewportHeight));
            }
        }
    }

    public override void Draw(Rectangle bounds)
    {
        float btnH = Theme.RowHeight;
        float rowH = Theme.RowHeight;

        _backBtn.Draw();
        _runBtn.Draw();
        _continueBtn.Draw();

        float tabsY = bounds.Y + btnH + HeaderBottomGap;
        float cursorX = bounds.X;
        float cursorY = tabsY;

        for (int i = 0; i < _fileTabButtons.Count; i++)
        {
            float w = MeasureBtn(_fileTabButtons[i].Text);
            if (cursorX > bounds.X && cursorX + w > bounds.X + bounds.Width)
            {
                cursorX = bounds.X;
                cursorY += btnH + ControlGap;
            }
            _fileTabButtons[i].Draw();
            cursorX += w + ControlGap;
        }

        float diffBoxY = (_fileTabButtons.Count > 0 ? cursorY + btnH + ControlGap : tabsY);
        float diffBoxH = Math.Max(100f, bounds.Y + bounds.Height - diffBoxY);
        Rectangle diffBounds = new Rectangle(bounds.X, diffBoxY, bounds.Width, diffBoxH);

        Raylib.DrawRectangleRec(diffBounds, Theme.SurfaceBg);
        Raylib.DrawRectangleLinesEx(diffBounds, 2, Theme.Border);

        Raylib.BeginScissorMode((int)diffBounds.X + 2, (int)diffBounds.Y + 2, (int)diffBounds.Width - 4 - ScrollbarWidth, (int)diffBounds.Height - 4);

        float startY = diffBounds.Y + 8f - _scrollY;
        float startX = diffBounds.X + 12f - _scrollX;

        for (int i = 0; i < _currentLines.Count; i++)
        {
            float y = startY + i * rowH;
            if (y + rowH < diffBounds.Y || y > diffBounds.Y + diffBounds.Height)
                continue;

            DiffLine line = _currentLines[i];
            Rectangle rowRect = new Rectangle(diffBounds.X + 2, y, diffBounds.Width - 4 - ScrollbarWidth, rowH);

            string prefix = "  ";
            Color textColor = _unchangedText;

            if (line.Kind == DiffLineKind.Added)
            {
                Raylib.DrawRectangleRec(rowRect, _addedBg);
                prefix = "+ ";
                textColor = _addedText;
            }
            else if (line.Kind == DiffLineKind.Removed)
            {
                Raylib.DrawRectangleRec(rowRect, _removedBg);
                prefix = "- ";
                textColor = _removedText;
            }

            int textY = (int)(y + (rowH - Theme.FontSize) / 2f);
            Raylib.DrawText($"{prefix}{line.Text}", (int)startX, textY, Theme.FontSize, textColor);
        }

        Raylib.EndScissorMode();

        float totalHeight = _currentLines.Count * rowH;
        float viewportHeight = diffBounds.Height - 16f;
        _scrollbar.Draw(GetTrackBounds(diffBounds), _scrollY, totalHeight, viewportHeight, _diffMarkers);
    }
}
