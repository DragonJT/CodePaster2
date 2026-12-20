using System;
using System.IO;
using System.Linq;
using Raylib_cs;

public class BeginProjectPage : Page
{
    private readonly AppState _state;
    private readonly TextEditor _nameEditor;
    private readonly Button _startNewBtn;
    private readonly DropdownMenu _loadDropdown;
    private const float ControlGap = 12f;

    public override bool ShowProjectHeader => false;

    public BeginProjectPage(AppState state) : base("Begin Project")
    {
        _state = state;

        _nameEditor = new TextEditor(new Rectangle())
        {
            Text = "MyProject",
            IsFocused = true
        };

        _startNewBtn = new Button(new Rectangle(), "Start Project")
        {
            NormalColor = new Color(36, 98, 58, 255),
            HoverColor = new Color(46, 128, 75, 255)
        };
        _startNewBtn.OnClick += StartNewProject;

        _loadDropdown = new DropdownMenu(new Rectangle(), "Load Existing v", Array.Empty<string>());
        _loadDropdown.TriggerButton.NormalColor = Theme.Accent;
        _loadDropdown.TriggerButton.HoverColor = Theme.AccentHover;
        _loadDropdown.TriggerButton.OnClick += () =>
        {
            if (_loadDropdown.IsOpen)
                RefreshSavedProjectsList();
        };
        _loadDropdown.OnOptionSelected += selectedSave =>
        {
            if (selectedSave.StartsWith("(")) return;

            string fullPath = Path.Combine(AppState.GetSavesFolder(), $"{selectedSave}.json");
            _state.LoadAndGenerateFromLogs(fullPath);
            Manager.SwitchTo<ProjectViewPage>();
        };
    }

    public override void OnEnter()
    {
        _nameEditor.Text = string.IsNullOrWhiteSpace(_state.ProjectName) ? "MyProject" : _state.ProjectName;
        _nameEditor.IsFocused = true;
        RefreshSavedProjectsList();
    }

    private void StartNewProject()
    {
        string cleanName = _nameEditor.Text.Replace("\n", "").Replace("\r", "").Trim();
        if (string.IsNullOrWhiteSpace(cleanName))
            cleanName = "MyProject";

        // Reset state for a fresh project with the chosen name
        _state.ProjectName = cleanName;
        _state.ProjectFolders.Clear();
        _state.ProjectFolders.Add("");
        _state.ProjectFiles.Clear();
        _state.PromptLogs.Clear();
        _state.CurrentPrompt = "";
        _state.CodeBlocks.Clear();

        Manager.SwitchTo<ProjectViewPage>();
    }

    private void RefreshSavedProjectsList()
    {
        _loadDropdown.Options.Clear();

        string savesDir = AppState.GetSavesFolder();
        var files = Directory.GetFiles(savesDir, "*.json")
            .Select(Path.GetFileNameWithoutExtension)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (files.Count == 0)
        {
            _loadDropdown.Options.Add("(No saved projects)");
        }
        else
        {
            _loadDropdown.Options.AddRange(files!);
        }
    }

    public override void Update(Rectangle bounds)
    {
        float btnH = Theme.RowHeight;
        float inputH = Theme.RowHeight + 16f;
        float boxWidth = Math.Min(540f, bounds.Width);
        float startX = bounds.X + (bounds.Width - boxWidth) / 2f;
        float startY = bounds.Y + Math.Max(40f, (bounds.Height - (inputH + btnH + ControlGap)) / 2f);

        // Project Name Input
        _nameEditor.Resize(new Rectangle(startX, startY, boxWidth, inputH));
        if (!_loadDropdown.IsOpen)
        {
            _nameEditor.Update();
        }

        // Keep input single-line (and pressing Enter submits)
        if (_nameEditor.Text.Contains('\n'))
        {
            _nameEditor.Text = _nameEditor.Text.Replace("\n", "");
            StartNewProject();
            return;
        }

        float btnY = startY + inputH + ControlGap;
        float startW = Raylib.MeasureText(_startNewBtn.Text, Theme.FontSize) + 28f;
        float loadW = Raylib.MeasureText(_loadDropdown.TriggerButton.Text, Theme.FontSize) + 28f;

        _startNewBtn.Bounds = new Rectangle(startX, btnY, startW, btnH);
        _loadDropdown.TriggerButton.Bounds = new Rectangle(startX + boxWidth - loadW, btnY, loadW, btnH);

        if (!_loadDropdown.IsOpen)
        {
            _startNewBtn.Update();
        }
        _loadDropdown.Update();
    }

    public override void Draw(Rectangle bounds)
    {
        _nameEditor.Draw();
        _startNewBtn.Draw();
        _loadDropdown.DrawTrigger();

        // Draw open dropdown menu on top
        _loadDropdown.DrawMenu();
    }
}
