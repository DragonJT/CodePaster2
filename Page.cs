using System.Collections.Generic;
using Raylib_cs;

public abstract class Page
{
    public string Title { get; }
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
    private readonly List<Page> _pages = new();
    private int _activeIndex = 0;

    public Page ActivePage => _pages[_activeIndex];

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
        ActivePage.Draw(GetContentBounds(margin));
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
