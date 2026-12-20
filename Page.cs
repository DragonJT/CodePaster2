using System;
using System.Collections.Generic;
using Raylib_cs;

public abstract class Page
{
    public string Title { get; }
    public virtual bool ShowProjectHeader => true;
    protected PageManager Manager { get; private set; } = null!;

    protected Page(string title)
    {
        Title = title;
    }

    internal void AttachManager(PageManager manager) => Manager = manager;

    public virtual void OnEnter() { }
    public virtual void OnExit() { }
    public abstract void Update(Rectangle contentBounds);
    public abstract void Draw(Rectangle contentBounds);
}

public class PageManager
{
    private readonly AppState _state;
    private readonly List<Page> _pages = new();
    private int _activeIndex = 0;

    public Page ActivePage => _pages[_activeIndex];

    public PageManager(AppState state)
    {
        _state = state;
    }

    public void AddPage(Page page)
    {
        page.AttachManager(this);
        _pages.Add(page);

        if (_pages.Count == 1)
            page.OnEnter();
    }

    public void SwitchTo(int index)
    {
        if (index < 0 || index >= _pages.Count || index == _activeIndex) return;

        _pages[_activeIndex].OnExit();
        _activeIndex = index;
        _pages[_activeIndex].OnEnter();
    }

    public void SwitchTo<T>() where T : Page
    {
        int index = _pages.FindIndex(p => p is T);
        if (index != -1) SwitchTo(index);
    }

    public void Update(int margin = 20)
    {
        if (_pages.Count == 0) return;
        ActivePage.Update(GetContentBounds(margin));
    }

    public void Draw(int margin = 20)
    {
        if (_pages.Count == 0) return;

        Rectangle contentBounds = GetContentBounds(margin);
        ActivePage.Draw(contentBounds);

        // Draw centered project name on the exact same top row as the page's top buttons
        if (ActivePage.ShowProjectHeader && !string.IsNullOrWhiteSpace(_state.ProjectName))
        {
            int textWidth = Raylib.MeasureText(_state.ProjectName, Theme.FontSize);
            int textX = (int)(contentBounds.X + (contentBounds.Width - textWidth) / 2f);
            int textY = (int)(contentBounds.Y + (Theme.RowHeight - Theme.FontSize) / 2f);

            Raylib.DrawText(_state.ProjectName, textX, textY, Theme.FontSize, Theme.TextPrimary);
        }
    }

    private static Rectangle GetContentBounds(int margin)
    {
        return new Rectangle(
            margin,
            margin,
            Raylib.GetScreenWidth() - margin * 2,
            Raylib.GetScreenHeight() - margin * 2
        );
    }
}

