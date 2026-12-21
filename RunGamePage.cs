using System;
using System.Numerics;
using System.Reflection;
using Raylib_cs;

public class RunGamePage : Page
{
    private readonly AppState _state;
    private readonly TextEditor _outputEditor;
    private readonly Button _stopBtn;
    private readonly Button _restartBtn;

    private CompiledGameSession? _session;
    private RenderTexture2D _viewportTexture;
    private int _texWidth = 0;
    private int _texHeight = 0;
    private bool _hasError = false;
    private bool _isInitOnly = false;
    private int _lastConsoleLength = 0;

    private const float ControlGap = 8f;

    public RunGamePage(AppState state) : base("Run Game")
    {
        _state = state;

        _outputEditor = new TextEditor(new Rectangle())
        {
            IsFocused = false,
            IsReadOnly = true,
            BackgroundColor = new Color(18, 18, 22, 255)
        };

        _stopBtn = new Button(new Rectangle(), "<- Stop & Back")
        {
            NormalColor = new Color(115, 45, 50, 255),
            HoverColor = new Color(150, 55, 60, 255)
        };
        _stopBtn.OnClick += () => Manager.SwitchTo<ProjectViewPage>();

        _restartBtn = new Button(new Rectangle(), "Restart")
        {
            NormalColor = Theme.ControlBg,
            HoverColor = Theme.ControlHover
        };
        _restartBtn.OnClick += StartSession;
    }

    public override void OnEnter()
    {
        StartSession();
    }

    public override void OnExit()
    {
        CleanupSession();
    }

    private void SetOutputText(string text, bool isError)
    {
        _hasError = isError;
        _outputEditor.Text = text;
        _outputEditor.TextColor = isError ? new Color(240, 110, 110, 255) : new Color(135, 225, 160, 255);
        Color border = isError ? new Color(150, 45, 50, 255) : new Color(36, 98, 58, 255);
        _outputEditor.FocusedBorderColor = border;
        _outputEditor.UnfocusedBorderColor = border;
        if (isError) _outputEditor.IsFocused = true;
    }

    private void StartSession()
    {
        CleanupSession();
        _hasError = false;
        _isInitOnly = false;
        _lastConsoleLength = 0;
        _outputEditor.Text = "";

        var result = RoslynRunner.CompileGame(_state.ProjectFiles);
        if (!result.Success || result.Session == null)
        {
            SetOutputText(result.Message, isError: true);
            return;
        }

        _session = result.Session;
        _isInitOnly = !_session.HasLoopMethods;

        float viewX = 20f;
        float viewY = 20f + Theme.RowHeight + ControlGap;
        int initialW = Math.Max(64, Raylib.GetScreenWidth() - 40);
        int initialH = Math.Max(64, Raylib.GetScreenHeight() - 40 - (int)Theme.RowHeight - (int)ControlGap);

        EnsureRenderTextureSize(initialW, initialH);
        _session.SetViewportSize(_texWidth, _texHeight);

        Vector2 rawMouse = Raylib.GetMousePosition();
        _session.SetMousePosition(new Vector2(rawMouse.X - viewX, rawMouse.Y - viewY));

        try
        {
            Raylib.BeginTextureMode(_viewportTexture);
            Raylib.ClearBackground(new Color(18, 18, 22, 255));
            _session.InvokeInit();
            Raylib.EndTextureMode();

            if (_session.IsExitRequested)
            {
                Manager.SwitchTo<ProjectViewPage>();
                return;
            }

            SyncLiveConsoleOutput();

            if (_isInitOnly && string.IsNullOrWhiteSpace(_session.ConsoleOutput))
            {
                SetOutputText($"{_session.ClassName}.Init() finished.", isError: false);
            }
        }
        catch (TargetInvocationException tie)
        {
            Raylib.EndTextureMode();
            SetOutputText($"[Init Error] {tie.InnerException?.GetType().Name}: {tie.InnerException?.Message}\n{tie.InnerException?.StackTrace}", isError: true);
            CleanupSession();
        }
        catch (Exception ex)
        {
            Raylib.EndTextureMode();
            SetOutputText($"[Init Error] {ex.Message}\n{ex.StackTrace}", isError: true);
            CleanupSession();
        }
    }

    private void SyncLiveConsoleOutput()
    {
        if (_session == null) return;

        string currentOutput = _session.ConsoleOutput;
        if (currentOutput.Length != _lastConsoleLength)
        {
            _lastConsoleLength = currentOutput.Length;
            SetOutputText(currentOutput.TrimEnd('\n'), isError: false);
        }
    }

    private void CleanupSession()
    {
        _session?.Dispose();
        _session = null;

        if (_texWidth > 0 && _texHeight > 0)
        {
            Raylib.UnloadRenderTexture(_viewportTexture);
            _texWidth = 0;
            _texHeight = 0;
        }
    }

    private void EnsureRenderTextureSize(int width, int height)
    {
        width = Math.Max(64, width);
        height = Math.Max(64, height);

        if (width == _texWidth && height == _texHeight) return;

        if (_texWidth > 0 && _texHeight > 0)
        {
            Raylib.UnloadRenderTexture(_viewportTexture);
        }

        _viewportTexture = Raylib.LoadRenderTexture(width, height);
        _texWidth = width;
        _texHeight = height;
    }

    private void UpdateSessionViewportAndMouse(Rectangle viewBounds)
    {
        if (_session == null) return;

        _session.SetViewportSize(_texWidth, _texHeight);

        Vector2 rawMouse = Raylib.GetMousePosition();
        Vector2 localMouse = new Vector2(rawMouse.X - viewBounds.X, rawMouse.Y - viewBounds.Y);
        _session.SetMousePosition(localMouse);
    }

    private bool ShouldShowConsolePanel()
    {
        return _isInitOnly || _lastConsoleLength > 0;
    }

    public override void Update(Rectangle bounds)
    {
        float btnH = Theme.RowHeight;

        float stopW = Raylib.MeasureText(_stopBtn.Text, Theme.FontSize) + 28f;
        float restartW = Raylib.MeasureText(_restartBtn.Text, Theme.FontSize) + 28f;

        _stopBtn.Bounds = new Rectangle(bounds.X, bounds.Y, stopW, btnH);
        _restartBtn.Bounds = new Rectangle(bounds.X + bounds.Width - restartW, bounds.Y, restartW, btnH);

        _stopBtn.Update();
        _restartBtn.Update();

        float viewY = bounds.Y + btnH + ControlGap;
        float viewH = bounds.Height - btnH - ControlGap;
        Rectangle fullArea = new Rectangle(bounds.X, viewY, bounds.Width, viewH);

        if (_hasError)
        {
            _outputEditor.Resize(fullArea);
            _outputEditor.Update();
            return;
        }

        if (_session == null) return;

        bool showConsole = ShouldShowConsolePanel();
        float consoleH = showConsole ? Math.Min(200f, viewH * 0.35f) : 0f;
        float consoleGap = showConsole ? ControlGap : 0f;

        Rectangle gameBounds = new Rectangle(fullArea.X, fullArea.Y, fullArea.Width, fullArea.Height - consoleH - consoleGap);
        Rectangle consoleBounds = new Rectangle(fullArea.X, gameBounds.Y + gameBounds.Height + consoleGap, fullArea.Width, consoleH);

        if (_isInitOnly)
        {
            _outputEditor.Resize(consoleBounds);
            _outputEditor.Update();
            return;
        }

        // Standard Update/Draw loop mode
        EnsureRenderTextureSize((int)gameBounds.Width, (int)gameBounds.Height);
        UpdateSessionViewportAndMouse(gameBounds);

        try
        {
            _session.InvokeUpdate(Raylib.GetFrameTime());

            if (_session.IsExitRequested)
            {
                Manager.SwitchTo<ProjectViewPage>();
                return;
            }

            Raylib.BeginTextureMode(_viewportTexture);
            Raylib.ClearBackground(new Color(18, 18, 22, 255));
            _session.InvokeDraw();
            Raylib.EndTextureMode();

            SyncLiveConsoleOutput();

            if (ShouldShowConsolePanel())
            {
                _outputEditor.Resize(consoleBounds);
                _outputEditor.Update();
            }
        }
        catch (TargetInvocationException tie)
        {
            Raylib.EndTextureMode();
            SetOutputText($"[Runtime Exception] {tie.InnerException?.GetType().Name}: {tie.InnerException?.Message}\n{tie.InnerException?.StackTrace}", isError: true);
            CleanupSession();
        }
        catch (Exception ex)
        {
            Raylib.EndTextureMode();
            SetOutputText($"[Runtime Error] {ex.Message}\n{ex.StackTrace}", isError: true);
            CleanupSession();
        }
    }

    public override void Draw(Rectangle bounds)
    {
        float btnH = Theme.RowHeight;
        _stopBtn.Draw();
        _restartBtn.Draw();

        float viewY = bounds.Y + btnH + ControlGap;
        float viewH = bounds.Height - btnH - ControlGap;
        Rectangle fullArea = new Rectangle(bounds.X, viewY, bounds.Width, viewH);

        if (_hasError)
        {
            _outputEditor.Draw();
            return;
        }

        bool showConsole = ShouldShowConsolePanel();
        float consoleH = showConsole ? Math.Min(200f, viewH * 0.35f) : 0f;
        float consoleGap = showConsole ? ControlGap : 0f;

        Rectangle gameBounds = new Rectangle(fullArea.X, fullArea.Y, fullArea.Width, fullArea.Height - consoleH - consoleGap);

        Raylib.DrawRectangleRec(gameBounds, new Color(15, 15, 18, 255));
        Raylib.DrawRectangleLinesEx(gameBounds, 2, Theme.Border);

        if (_session != null && _texWidth > 0 && _texHeight > 0)
        {
            Rectangle sourceRec = new Rectangle(0, 0, _texWidth, -_texHeight);
            Raylib.DrawTextureRec(_viewportTexture.Texture, sourceRec, new Vector2(gameBounds.X, gameBounds.Y), Color.White);
        }

        if (showConsole)
        {
            _outputEditor.Draw();
        }
    }
}
