using System;
using System.Numerics;
using System.Reflection;
using Raylib_cs;

public class RunGamePage : Page
{
    private readonly AppState _state;
    private readonly TextEditor _errorEditor;
    private readonly Button _stopBtn;
    private readonly Button _restartBtn;

    private CompiledGameSession? _session;
    private RenderTexture2D _viewportTexture;
    private int _texWidth = 0;
    private int _texHeight = 0;
    private bool _hasError = false;

    private const float ControlGap = 8f;

    public RunGamePage(AppState state) : base("Run Game")
    {
        _state = state;

        _errorEditor = new TextEditor(new Rectangle())
        {
            IsFocused = false,
            IsReadOnly = true,
            BackgroundColor = new Color(18, 18, 22, 255),
            TextColor = new Color(240, 110, 110, 255),
            FocusedBorderColor = new Color(150, 45, 50, 255),
            UnfocusedBorderColor = new Color(150, 45, 50, 255)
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

    private void SetRuntimeError(string errorMessage)
    {
        _hasError = true;
        _errorEditor.Text = errorMessage;
        _errorEditor.IsFocused = true;
    }

    private void StartSession()
    {
        CleanupSession();
        _hasError = false;
        _errorEditor.Text = "";

        var result = RoslynRunner.CompileGame(_state.ProjectFiles);
        if (!result.Success || result.Session == null)
        {
            SetRuntimeError(result.Message);
            return;
        }

        _session = result.Session;

        // Calculate initial viewport dimensions and mouse coordinates before Init() runs
        float viewX = 20f;
        float viewY = 20f + Theme.RowHeight + ControlGap;
        int initialW = Math.Max(64, Raylib.GetScreenWidth() - 40);
        int initialH = Math.Max(64, Raylib.GetScreenHeight() - 40 - (int)Theme.RowHeight - (int)ControlGap);

        _session.SetViewportSize(initialW, initialH);

        Vector2 rawMouse = Raylib.GetMousePosition();
        _session.SetMousePosition(new Vector2(rawMouse.X - viewX, rawMouse.Y - viewY));

        try
        {
            _session.InvokeInit();
            if (_session.IsExitRequested)
            {
                Manager.SwitchTo<ProjectViewPage>();
                return;
            }
        }
        catch (TargetInvocationException tie)
        {
            SetRuntimeError($"[Init Error] {tie.InnerException?.GetType().Name}: {tie.InnerException?.Message}\n{tie.InnerException?.StackTrace}");
            CleanupSession();
        }
        catch (Exception ex)
        {
            SetRuntimeError($"[Init Error] {ex.Message}\n{ex.StackTrace}");
            CleanupSession();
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
        Rectangle viewBounds = new Rectangle(bounds.X, viewY, bounds.Width, viewH);

        if (_hasError)
        {
            _errorEditor.Resize(viewBounds);
            _errorEditor.Update();
            return;
        }

        if (_session == null) return;

        EnsureRenderTextureSize((int)bounds.Width, (int)viewH);
        UpdateSessionViewportAndMouse(viewBounds);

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
        }
        catch (TargetInvocationException tie)
        {
            Raylib.EndTextureMode();
            SetRuntimeError($"[Runtime Exception] {tie.InnerException?.GetType().Name}: {tie.InnerException?.Message}\n{tie.InnerException?.StackTrace}");
            CleanupSession();
        }
        catch (Exception ex)
        {
            Raylib.EndTextureMode();
            SetRuntimeError($"[Runtime Error] {ex.Message}\n{ex.StackTrace}");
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
        Rectangle viewBounds = new Rectangle(bounds.X, viewY, bounds.Width, viewH);

        if (_hasError)
        {
            _errorEditor.Draw();
            return;
        }

        Raylib.DrawRectangleRec(viewBounds, new Color(15, 15, 18, 255));
        Raylib.DrawRectangleLinesEx(viewBounds, 2, Theme.Border);

        if (_session != null && _texWidth > 0 && _texHeight > 0)
        {
            Rectangle sourceRec = new Rectangle(0, 0, _texWidth, -_texHeight);
            Raylib.DrawTextureRec(_viewportTexture.Texture, sourceRec, new Vector2(viewBounds.X, viewBounds.Y), Color.White);
        }
    }
}
