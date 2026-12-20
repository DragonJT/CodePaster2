using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Raylib_cs;

public class ProjectViewPage : Page
{
    private class TreeRow
    {
        public string Label { get; set; } = "";
        public int Depth { get; set; }
        public bool IsFolder { get; set; }
        public string FolderPath { get; set; } = "";
        public InMemoryProjectFile? File { get; set; }
    }

    private readonly AppState _state;
    private readonly CodeEditor _codeViewer;
    private readonly TextEditor _consoleEditor;
    private readonly Button _newPromptBtn;
    private readonly Button _undoBtn;
    private readonly Button _switchProjectBtn;
    private readonly DropdownMenu _loadDropdown;
    private readonly Button _runBtn;

    private readonly HashSet<string> _collapsedFolders = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<TreeRow> _visibleRows = new();

    private InMemoryProjectFile? _selectedFile;
    private float _treeScrollY = 0f;
    private int _hoveredRowIndex = -1;

    private bool _hasConsoleMessage = false;
    private bool _runSucceeded = true;

    private const float Gap = 16f;
    private const float ControlGap = 8f;
    private const float IndentWidth = 22f;
    private const int ScrollbarWidth = 8;

    private readonly Color _treeBgColor = new Color(25, 25, 28, 255);
    private readonly Color _rowHoverColor = new Color(42, 45, 50, 255);
    private readonly Color _rowSelectedColor = new Color(38, 79, 120, 255);
    private readonly Color _folderColor = new Color(220, 190, 120, 255);
    private readonly Color _fileColor = new Color(212, 212, 212, 255);

    public ProjectViewPage(AppState state) : base("Project View")
    {
        _state = state;

        _codeViewer = new CodeEditor(new Rectangle())
        {
            Text = "// Select a file from the project tree on the left...",
            IsFocused = false,
            IsReadOnly = true
        };

        _consoleEditor = new TextEditor(new Rectangle())
        {
            IsFocused = false,
            IsReadOnly = true,
            BackgroundColor = new Color(18, 18, 20, 255)
        };

        _newPromptBtn = new Button(new Rectangle(), "+ New Prompt")
        {
            NormalColor = Theme.Accent,
            HoverColor = Theme.AccentHover
        };
        _newPromptBtn.OnClick += () => Manager.SwitchTo<PromptLogPage>();

        _undoBtn = new Button(new Rectangle(), "Undo");
        _undoBtn.OnClick += () => Manager.SwitchTo<UndoPage>();

        _switchProjectBtn = new Button(new Rectangle(), "Projects")
        {
            NormalColor = Theme.ControlBg,
            HoverColor = Theme.ControlHover
        };
        _switchProjectBtn.OnClick += () => Manager.SwitchTo<BeginProjectPage>();

        _loadDropdown = new DropdownMenu(new Rectangle(), "Load v", Array.Empty<string>());
        _loadDropdown.TriggerButton.NormalColor = Theme.ControlBg;
        _loadDropdown.TriggerButton.HoverColor = Theme.ControlHover;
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

            _selectedFile = _state.ProjectFiles.FirstOrDefault();
            _codeViewer.Text = _selectedFile?.Code ?? "// Loaded project has no files.";
            SetConsoleMessage($"Loaded '{selectedSave}' ({_state.PromptLogs.Count} prompt log(s) replayed).", success: true);
        };

        _runBtn = new Button(new Rectangle(), "Run")
        {
            NormalColor = new Color(36, 98, 58, 255),
            HoverColor = new Color(46, 128, 75, 255)
        };
        _runBtn.OnClick += StartRoslynRun;
    }

    public override void OnEnter()
    {
        RefreshSavedProjectsList();

        if (_selectedFile == null || !_state.ProjectFiles.Contains(_selectedFile))
        {
            _selectedFile = _state.ProjectFiles.FirstOrDefault();
        }

        _codeViewer.Text = _selectedFile != null
            ? _selectedFile.Code
            : $"// Project '{_state.ProjectName}' has no files yet. Click '+ New Prompt' to begin!";
    }

    private void SetConsoleMessage(string message, bool success)
    {
        _hasConsoleMessage = !string.IsNullOrEmpty(message);
        _runSucceeded = success;

        _consoleEditor.Text = message;
        _consoleEditor.TextColor = success ? new Color(130, 210, 145, 255) : new Color(240, 110, 110, 255);
        Color borderColor = success ? new Color(36, 98, 58, 255) : new Color(150, 45, 50, 255);
        _consoleEditor.FocusedBorderColor = borderColor;
        _consoleEditor.UnfocusedBorderColor = borderColor;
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
            _loadDropdown.Options.Add("(No saved projects)");
        else
            _loadDropdown.Options.AddRange(files!);
    }

    private void StartRoslynRun()
    {
        var checkResult = RoslynRunner.CompileGame(_state.ProjectFiles);
        if (!checkResult.Success)
        {
            SetConsoleMessage(checkResult.Message, success: false);
            return;
        }

        checkResult.Session?.Dispose();
        _hasConsoleMessage = false;
        _consoleEditor.Text = "";
        Manager.SwitchTo<RunGamePage>();
    }

    private void RebuildVisibleTree()
    {
        _visibleRows.Clear();

        var allFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "" };
        foreach (string folder in _state.ProjectFolders)
            AddFolderHierarchy(allFolders, folder);
        foreach (var file in _state.ProjectFiles)
            AddFolderHierarchy(allFolders, file.Folder);

        AddFolderNodesRecursive("", depth: 0, allFolders);
    }

    private static void AddFolderHierarchy(HashSet<string> set, string folderPath)
    {
        if (string.IsNullOrWhiteSpace(folderPath)) return;

        string[] parts = folderPath.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        string current = "";
        foreach (string part in parts)
        {
            current = string.IsNullOrEmpty(current) ? part : $"{current}/{part}";
            set.Add(current);
        }
    }

    private void AddFolderNodesRecursive(string currentFolder, int depth, HashSet<string> allFolders)
    {
        bool isCollapsed = !string.IsNullOrEmpty(currentFolder) && _collapsedFolders.Contains(currentFolder);

        if (!string.IsNullOrEmpty(currentFolder))
        {
            string folderName = currentFolder.Contains('/')
                ? currentFolder[(currentFolder.LastIndexOf('/') + 1)..]
                : currentFolder;

            _visibleRows.Add(new TreeRow
            {
                Label = folderName,
                Depth = depth,
                IsFolder = true,
                FolderPath = currentFolder
            });

            if (isCollapsed) return;
        }

        int childDepth = string.IsNullOrEmpty(currentFolder) ? 0 : depth + 1;

        var childFolders = allFolders
            .Where(f => !string.IsNullOrEmpty(f) && GetParentFolder(f).Equals(currentFolder, StringComparison.OrdinalIgnoreCase))
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase);

        foreach (string childFolder in childFolders)
            AddFolderNodesRecursive(childFolder, childDepth, allFolders);

        var childFiles = _state.ProjectFiles
            .Where(f => (f.Folder ?? "").Replace('\\', '/').Equals(currentFolder, StringComparison.OrdinalIgnoreCase))
            .OrderBy(f => f.FileName, StringComparer.OrdinalIgnoreCase);

        foreach (var file in childFiles)
        {
            _visibleRows.Add(new TreeRow
            {
                Label = file.FileName,
                Depth = childDepth,
                IsFolder = false,
                File = file
            });
        }
    }

    private static string GetParentFolder(string folderPath)
    {
        int lastSlash = folderPath.LastIndexOf('/');
        return lastSlash == -1 ? "" : folderPath[..lastSlash];
    }

    private static float MeasureBtn(string text) => Raylib.MeasureText(text, Theme.FontSize) + 28f;

    public override void Update(Rectangle bounds)
    {
        RebuildVisibleTree();

        Vector2 mousePos = Raylib.GetMousePosition();
        float btnHeight = Theme.RowHeight;
        float rowHeight = Theme.RowHeight;

        // Top Toolbar
        float newPromptW = MeasureBtn(_newPromptBtn.Text);
        _newPromptBtn.Bounds = new Rectangle(bounds.X, bounds.Y, newPromptW, btnHeight);

        float undoW = MeasureBtn(_undoBtn.Text);
        _undoBtn.Bounds = new Rectangle(bounds.X + newPromptW + ControlGap, bounds.Y, undoW, btnHeight);

        _newPromptBtn.Update();
        _undoBtn.Update();

        float runW = MeasureBtn(_runBtn.Text);
        float loadW = MeasureBtn(_loadDropdown.TriggerButton.Text);
        float switchW = MeasureBtn(_switchProjectBtn.Text);

        float runX = bounds.X + bounds.Width - runW;
        float loadX = runX - ControlGap - loadW;
        float switchX = loadX - ControlGap - switchW;

        _switchProjectBtn.Bounds = new Rectangle(switchX, bounds.Y, switchW, btnHeight);
        _loadDropdown.TriggerButton.Bounds = new Rectangle(loadX, bounds.Y, loadW, btnHeight);
        _runBtn.Bounds = new Rectangle(runX, bounds.Y, runW, btnHeight);

        if (!_loadDropdown.IsOpen)
        {
            _switchProjectBtn.Update();
            _runBtn.Update();
        }
        _loadDropdown.Update();

        float consoleH = _hasConsoleMessage ? 150f : 0f;
        float consoleGap = _hasConsoleMessage ? ControlGap : 0f;

        float bodyY = bounds.Y + btnHeight + ControlGap;
        float bodyH = bounds.Height - btnHeight - ControlGap - consoleH - consoleGap;
        float treeWidth = Math.Clamp(bounds.Width * 0.28f, 240f, 450f);
        float editorX = bounds.X + treeWidth + Gap;
        float editorWidth = bounds.Width - treeWidth - Gap;

        Rectangle treeBounds = new Rectangle(bounds.X, bodyY, treeWidth, bodyH);
        Rectangle editorBounds = new Rectangle(editorX, bodyY, editorWidth, bodyH);

        // Tree scrolling & click handling
        float totalTreeHeight = _visibleRows.Count * rowHeight;
        float maxTreeScroll = Math.Max(0f, totalTreeHeight - treeBounds.Height);

        bool isTreeHovered = !_loadDropdown.IsOpen && Raylib.CheckCollisionPointRec(mousePos, treeBounds);
        if (isTreeHovered)
        {
            float wheel = Raylib.GetMouseWheelMove();
            if (wheel != 0) _treeScrollY -= wheel * rowHeight * 2f;
        }
        _treeScrollY = Math.Clamp(_treeScrollY, 0f, maxTreeScroll);

        _hoveredRowIndex = -1;
        if (isTreeHovered)
        {
            float localY = mousePos.Y - treeBounds.Y + _treeScrollY;
            int idx = (int)(localY / rowHeight);
            if (idx >= 0 && idx < _visibleRows.Count)
            {
                _hoveredRowIndex = idx;

                if (Raylib.IsMouseButtonPressed(MouseButton.Left))
                {
                    TreeRow clicked = _visibleRows[idx];
                    if (clicked.IsFolder)
                    {
                        if (!_collapsedFolders.Remove(clicked.FolderPath))
                            _collapsedFolders.Add(clicked.FolderPath);
                    }
                    else if (clicked.File != null)
                    {
                        _selectedFile = clicked.File;
                        _codeViewer.Text = _selectedFile.Code;
                        _codeViewer.IsFocused = true;
                        _consoleEditor.IsFocused = false;
                    }
                }
            }
        }

        // Update Read-Only CodeViewer
        _codeViewer.Resize(editorBounds);
        if (!_loadDropdown.IsOpen)
        {
            _codeViewer.Update();
        }

        // Update Read-Only Console Editor (supports selection & Ctrl+C copy)
        if (_hasConsoleMessage)
        {
            Rectangle consoleBounds = new Rectangle(bounds.X, bodyY + bodyH + consoleGap, bounds.Width, consoleH);
            _consoleEditor.Resize(consoleBounds);
            if (!_loadDropdown.IsOpen)
            {
                _consoleEditor.Update();
            }

            if (Raylib.IsMouseButtonPressed(MouseButton.Left) && !_loadDropdown.IsOpen)
            {
                if (Raylib.CheckCollisionPointRec(mousePos, _consoleEditor.Bounds))
                    _codeViewer.IsFocused = false;
                else if (Raylib.CheckCollisionPointRec(mousePos, _codeViewer.Bounds))
                    _consoleEditor.IsFocused = false;
            }
        }
    }

    public override void Draw(Rectangle bounds)
    {
        float btnHeight = Theme.RowHeight;
        float rowHeight = Theme.RowHeight;

        _newPromptBtn.Draw();
        _undoBtn.Draw();
        _switchProjectBtn.Draw();
        _loadDropdown.DrawTrigger();
        _runBtn.Draw();

        float consoleH = _hasConsoleMessage ? 150f : 0f;
        float consoleGap = _hasConsoleMessage ? ControlGap : 0f;

        float bodyY = bounds.Y + btnHeight + ControlGap;
        float bodyH = bounds.Height - btnHeight - ControlGap - consoleH - consoleGap;
        float treeWidth = Math.Clamp(bounds.Width * 0.28f, 240f, 450f);
        float editorX = bounds.X + treeWidth + Gap;
        float editorWidth = bounds.Width - treeWidth - Gap;

        Rectangle treeBounds = new Rectangle(bounds.X, bodyY, treeWidth, bodyH);

        // Draw Left Tree Panel
        Raylib.DrawRectangleRec(treeBounds, _treeBgColor);
        Raylib.DrawRectangleLinesEx(treeBounds, 2, Theme.Border);

        Raylib.BeginScissorMode((int)treeBounds.X + 2, (int)treeBounds.Y + 2, (int)treeBounds.Width - 4, (int)treeBounds.Height - 4);

        for (int i = 0; i < _visibleRows.Count; i++)
        {
            float rowY = treeBounds.Y + (i * rowHeight) - _treeScrollY;
            if (rowY + rowHeight < treeBounds.Y || rowY > treeBounds.Y + treeBounds.Height)
                continue;

            TreeRow row = _visibleRows[i];
            Rectangle rowRect = new Rectangle(treeBounds.X + 2, rowY, treeBounds.Width - 4, rowHeight);

            bool isSelected = !row.IsFolder && row.File != null && row.File == _selectedFile;
            if (isSelected)
                Raylib.DrawRectangleRec(rowRect, _rowSelectedColor);
            else if (i == _hoveredRowIndex)
                Raylib.DrawRectangleRec(rowRect, _rowHoverColor);

            float textX = treeBounds.X + 12f + (row.Depth * IndentWidth);
            int textY = (int)(rowY + (rowHeight - Theme.FontSize) / 2f);

            if (row.IsFolder)
            {
                string arrow = _collapsedFolders.Contains(row.FolderPath) ? ">" : "v";
                Raylib.DrawText($"{arrow} [{row.Label}]", (int)textX, textY, Theme.FontSize, _folderColor);
            }
            else
            {
                Raylib.DrawText(row.Label, (int)textX, textY, Theme.FontSize, _fileColor);
            }
        }

        Raylib.EndScissorMode();

        // Tree Scrollbar
        float totalTreeHeight = _visibleRows.Count * rowHeight;
        if (totalTreeHeight > treeBounds.Height)
        {
            float trackX = treeBounds.X + treeBounds.Width - ScrollbarWidth - 3;
            float trackY = treeBounds.Y + 4;
            float trackH = treeBounds.Height - 8;

            Raylib.DrawRectangle((int)trackX, (int)trackY, ScrollbarWidth, (int)trackH, Theme.ControlBg);

            float thumbH = Math.Max(24f, (treeBounds.Height / totalTreeHeight) * trackH);
            float maxScroll = totalTreeHeight - treeBounds.Height;
            float ratio = Math.Clamp(_treeScrollY / maxScroll, 0f, 1f);
            float thumbY = trackY + ratio * (trackH - thumbH);

            Raylib.DrawRectangle((int)trackX, (int)thumbY, ScrollbarWidth, (int)thumbH, new Color(95, 95, 100, 255));
        }

        // Draw Right Read-Only CodeEditor
        _codeViewer.Draw();

        // Draw Read-Only Console TextEditor
        if (_hasConsoleMessage)
        {
            _consoleEditor.Draw();
        }

        // Draw Load Dropdown Popup ON TOP
        _loadDropdown.DrawMenu();
    }
}
