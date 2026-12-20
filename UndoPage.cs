using System;
using System.Collections.Generic;
using System.Numerics;
using Raylib_cs;

public class UndoPage : Page
{
    private readonly AppState _state;
    private readonly Button _backBtn;
    private readonly List<Button> _logButtons = new();

    private float _scrollY = 0f;
    private float _totalContentHeight = 0f;

    private const float ControlGap = 10f;
    private const float HeaderBottomGap = 14f;
    private const int ScrollbarWidth = 10;

    public UndoPage(AppState state) : base("Undo / History")
    {
        _state = state;

        _backBtn = new Button(new Rectangle(), "<- Back")
        {
            NormalColor = Theme.ControlBg,
            HoverColor = Theme.ControlHover
        };
        _backBtn.OnClick += () => Manager.SwitchTo<ProjectViewPage>();
    }

    public override void OnEnter()
    {
        _scrollY = 0f;
        RebuildLogButtons();
    }

    private void RebuildLogButtons()
    {
        _logButtons.Clear();

        for (int i = 0; i < _state.PromptLogs.Count; i++)
        {
            PromptLogEntry entry = _state.PromptLogs[i];
            string label = string.IsNullOrWhiteSpace(entry.Prompt)
                ? $"PromptLog #{i + 1}"
                : entry.Prompt.Trim();

            var btn = new Button(new Rectangle(), label)
            {
                NormalColor = Theme.ControlBg,
                HoverColor = Theme.ControlHover
            };

            btn.OnClick += () =>
            {
                _state.SelectedLogToView = entry;
                Manager.SwitchTo<ViewPromptLogPage>();
            };

            _logButtons.Add(btn);
        }
    }

    public override void Update(Rectangle bounds)
    {
        // Keep button list synced if logs changed
        if (_logButtons.Count != _state.PromptLogs.Count)
        {
            RebuildLogButtons();
        }

        Vector2 mousePos = Raylib.GetMousePosition();
        float btnHeight = Theme.RowHeight;

        // 1. Top Header Bar
        float backW = Raylib.MeasureText(_backBtn.Text, Theme.FontSize) + 28f;
        _backBtn.Bounds = new Rectangle(bounds.X, bounds.Y, backW, btnHeight);
        _backBtn.Update();

        // 2. Scrollable Button List below header
        float listY = bounds.Y + btnHeight + HeaderBottomGap;
        float listH = Math.Max(80f, bounds.Height - btnHeight - HeaderBottomGap);
        Rectangle listBounds = new Rectangle(bounds.X, listY, bounds.Width, listH);

        _totalContentHeight = _logButtons.Count * (btnHeight + ControlGap);
        float maxScroll = Math.Max(0f, _totalContentHeight - listBounds.Height);

        if (Raylib.CheckCollisionPointRec(mousePos, listBounds))
        {
            float wheel = Raylib.GetMouseWheelMove();
            if (wheel != 0)
            {
                _scrollY -= wheel * 45f;
            }
        }
        _scrollY = Math.Clamp(_scrollY, 0f, maxScroll);

        float itemWidth = listBounds.Width - ScrollbarWidth - 8f;
        float currentY = listBounds.Y - _scrollY;

        for (int i = 0; i < _logButtons.Count; i++)
        {
            var btn = _logButtons[i];
            btn.Bounds = new Rectangle(listBounds.X, currentY, itemWidth, btnHeight);

            if (btn.Bounds.Y + btn.Bounds.Height >= listBounds.Y && btn.Bounds.Y <= listBounds.Y + listBounds.Height)
            {
                btn.Update();
            }

            currentY += btnHeight + ControlGap;
        }
    }

    public override void Draw(Rectangle bounds)
    {
        float btnHeight = Theme.RowHeight;
        _backBtn.Draw();

        float listY = bounds.Y + btnHeight + HeaderBottomGap;
        float listH = Math.Max(80f, bounds.Height - btnHeight - HeaderBottomGap);
        Rectangle listBounds = new Rectangle(bounds.X, listY, bounds.Width, listH);

        Raylib.BeginScissorMode((int)listBounds.X, (int)listBounds.Y, (int)listBounds.Width, (int)listBounds.Height);

        foreach (var btn in _logButtons)
        {
            if (btn.Bounds.Y + btn.Bounds.Height >= listBounds.Y && btn.Bounds.Y <= listBounds.Y + listBounds.Height)
            {
                btn.Draw();
            }
        }

        Raylib.EndScissorMode();

        // Scrollbar
        if (_totalContentHeight > listBounds.Height)
        {
            float trackX = listBounds.X + listBounds.Width - ScrollbarWidth;
            float trackY = listBounds.Y;
            float trackH = listBounds.Height;

            Raylib.DrawRectangle((int)trackX, (int)trackY, ScrollbarWidth, (int)trackH, new Color(32, 32, 35, 255));

            float thumbH = Math.Max(30f, (listBounds.Height / _totalContentHeight) * trackH);
            float maxScroll = _totalContentHeight - listBounds.Height;
            float ratio = Math.Clamp(_scrollY / maxScroll, 0f, 1f);
            float thumbY = trackY + ratio * (trackH - thumbH);

            Raylib.DrawRectangle((int)trackX, (int)thumbY, ScrollbarWidth, (int)thumbH, new Color(95, 95, 100, 255));
        }
    }
}
