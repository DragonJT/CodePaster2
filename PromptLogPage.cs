using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Raylib_cs;

public class PromptLogPage : Page
{
    private static readonly List<IModification> AvailableModifications = DiscoverModifications();

    private static List<IModification> DiscoverModifications()
    {
        return AppDomain.CurrentDomain.GetAssemblies()
            .SelectMany(asm =>
            {
                try { return asm.GetTypes(); }
                catch { return Array.Empty<Type>(); }
            })
            .Where(t => typeof(IModification).IsAssignableFrom(t) && !t.IsInterface && !t.IsAbstract)
            .Select(t => (IModification)Activator.CreateInstance(t)!)
            .OrderBy(m => m.Order)
            .ThenBy(m => m.DisplayName)
            .ToList();
    }

    private static IModification CreateModificationByName(string displayName)
    {
        var template = AvailableModifications.FirstOrDefault(m =>
            m.DisplayName.Equals(displayName, StringComparison.OrdinalIgnoreCase))
            ?? AvailableModifications.First();

        return (IModification)Activator.CreateInstance(template.GetType())!;
    }

    private class CodeBlockItem
    {
        public IModification Modification { get; private set; }
        public ModificationContext Context { get; }

        public DropdownMenu TypeDropdown { get; }
        public DropdownMenu FolderDropdown { get; }
        public DropdownMenu TargetDropdown { get; }
        public CodeEditor Editor { get; }
        public Button RemoveButton { get; }

        private string _lastScannedCode = "";
        private string _lastProjectFingerprint = "";

        public CodeBlockItem(IModification modification, AppState state, ModificationContext? existingContext = null)
        {
            Modification = modification;
            Context = existingContext ?? new ModificationContext();

            // 1. Action Type Dropdown (built dynamically from discovered IModification classes)
            TypeDropdown = new DropdownMenu(
                bounds: new Rectangle(),
                buttonText: $"{Modification.DisplayName} v",
                options: AvailableModifications.Select(m => m.DisplayName)
            );
            TypeDropdown.TriggerButton.NormalColor = new Color(35, 65, 62, 255);
            TypeDropdown.TriggerButton.HoverColor = new Color(48, 92, 88, 255);
            TypeDropdown.TriggerButton.TextColor = new Color(110, 225, 200, 255);

            TypeDropdown.OnOptionSelected += selectedName =>
            {
                Modification = CreateModificationByName(selectedName);
                TypeDropdown.TriggerButton.Text = $"{Modification.DisplayName} v";
                TargetDropdown.IsOpen = false;
                FolderDropdown.IsOpen = false;

                // Reset target selection on strategy change
                Context.FileName = "";
                Context.ClassName = "";
                Context.MethodName = "";
                TargetDropdown.TriggerButton.Text = Modification.TargetPlaceholder;

                RefreshOptions(state, force: true);
            };

            // 2. Folder Dropdown
            var folderOptions = state.ProjectFolders
                .Select(f => string.IsNullOrEmpty(f) ? "(root)" : f)
                .ToList();
            if (folderOptions.Count == 0) folderOptions.Add("(root)");

            string folderLabel = string.IsNullOrEmpty(Context.Folder) ? "(root)" : Context.Folder;
            FolderDropdown = new DropdownMenu(
                bounds: new Rectangle(),
                buttonText: $"{folderLabel} v",
                options: folderOptions
            );
            FolderDropdown.TriggerButton.NormalColor = Theme.ControlBg;
            FolderDropdown.TriggerButton.HoverColor = Theme.ControlHover;
            FolderDropdown.TriggerButton.TextColor = Theme.TextMuted;

            FolderDropdown.OnOptionSelected += chosenFolder =>
            {
                Context.Folder = chosenFolder == "(root)" ? "" : chosenFolder;
                FolderDropdown.TriggerButton.Text = $"{chosenFolder} v";
            };

            // 3. Target Dropdown (delegated to active IModification)
            TargetDropdown = new DropdownMenu(
                bounds: new Rectangle(),
                buttonText: Modification.TargetPlaceholder,
                options: Array.Empty<string>()
            );
            TargetDropdown.TriggerButton.NormalColor = Theme.ControlBg;
            TargetDropdown.TriggerButton.HoverColor = Theme.ControlHover;
            TargetDropdown.TriggerButton.TextColor = Theme.TextPrimary;

            TargetDropdown.OnOptionSelected += selectedOption =>
            {
                if (selectedOption.StartsWith("(")) return;

                Modification.OnTargetSelected(state, selectedOption, Context, out string newLabel);
                TargetDropdown.TriggerButton.Text = newLabel;
            };

            // 4. Code Editor
            Editor = new CodeEditor(new Rectangle())
            {
                Text = Context.Code,
                IsFocused = false
            };

            // 5. Remove Button
            RemoveButton = new Button(new Rectangle(), "Remove")
            {
                NormalColor = new Color(75, 35, 38, 255),
                HoverColor = new Color(115, 45, 50, 255)
            };

            RefreshOptions(state, force: true);
        }

        public void RefreshOptions(AppState state, bool force = false)
        {
            Context.Code = Editor.Text;

            string projectFingerprint = string.Join("|", state.ProjectFiles.Select(f => $"{f.FullPath}:{f.Code.Length}"));
            if (!force && Editor.Text == _lastScannedCode && projectFingerprint == _lastProjectFingerprint)
                return;

            _lastScannedCode = Editor.Text;
            _lastProjectFingerprint = projectFingerprint;

            TargetDropdown.Options.Clear();
            TargetDropdown.Options.AddRange(Modification.GetTargetOptions(state, Editor.Text));

            if (Modification.TryAutoSelectTarget(state, Editor.Text, Context, out string autoLabel))
            {
                TargetDropdown.TriggerButton.Text = autoLabel;
            }
        }
    }

    private readonly AppState _state;
    private readonly TextEditor _promptEditor;
    private readonly List<CodeBlockItem> _codeBlocks = new();
    private readonly DropdownMenu _addBlockDropdown;
    private readonly Button _addToProjectBtn;
    private readonly Button _cancelBtn;

    private string _statusBanner = "";
    private float _statusTimer = 0f;

    private float _pageScrollY = 0f;
    private float _totalContentHeight = 0f;

    private const float PromptBoxHeight = 160f;
    private const float CodeBoxHeight = 250f;
    private const float SectionGap = 24f;
    private const float ControlGap = 8f;
    private const float HorizontalBtnPadding = 28f;
    private const int PageScrollbarWidth = 10;

    public PromptLogPage(AppState state) : base("Prompt & Code")
    {
        _state = state;

        _promptEditor = new TextEditor(new Rectangle())
        {
            Text = _state.CurrentPrompt,
            IsFocused = true
        };

        _addBlockDropdown = new DropdownMenu(
            bounds: new Rectangle(),
            buttonText: "+ Add Code Block v",
            options: AvailableModifications.Select(m => m.DisplayName)
        );
        _addBlockDropdown.TriggerButton.NormalColor = Theme.Accent;
        _addBlockDropdown.TriggerButton.HoverColor = Theme.AccentHover;

        _addBlockDropdown.OnOptionSelected += selectedName =>
        {
            AddCodeBlock(CreateModificationByName(selectedName), focusNew: true);
        };

        _addToProjectBtn = new Button(new Rectangle(), "Add to Project")
        {
            NormalColor = new Color(36, 98, 58, 255),
            HoverColor = new Color(46, 128, 75, 255)
        };
        _addToProjectBtn.OnClick += CommitBlocksToProject;

        _cancelBtn = new Button(new Rectangle(), "Cancel")
        {
            NormalColor = Theme.ControlBg,
            HoverColor = Theme.ControlHover
        };
        _cancelBtn.OnClick += () =>
        {
            // Discard draft and return to ProjectViewPage
            _promptEditor.Text = "";
            _state.CurrentPrompt = "";
            _codeBlocks.Clear();
            _state.CodeBlocks.Clear();
            _pageScrollY = 0f;
            SetActiveEditor(_promptEditor);

            Manager.SwitchTo<ProjectViewPage>();
        };
    }

    public override void OnEnter()
    {
        _promptEditor.Text = _state.CurrentPrompt;

        _codeBlocks.Clear();
        foreach (var blockData in _state.CodeBlocks)
        {
            AddCodeBlock(CreateModificationByName(blockData.ActionType), focusNew: false, existingContext: blockData.Context);
        }
    }

    public override void OnExit()
    {
        _state.CurrentPrompt = _promptEditor.Text;

        _state.CodeBlocks.Clear();
        foreach (var block in _codeBlocks)
        {
            block.Context.Code = block.Editor.Text;
            _state.CodeBlocks.Add(new CodeBlockData
            {
                ActionType = block.Modification.DisplayName,
                Context = block.Context
            });
        }
    }

    private void AddCodeBlock(IModification modification, bool focusNew, ModificationContext? existingContext = null)
    {
        var item = new CodeBlockItem(modification, _state, existingContext);

        item.RemoveButton.OnClick += () =>
        {
            bool wasFocused = item.Editor.IsFocused;
            _codeBlocks.Remove(item);
            if (wasFocused) SetActiveEditor(_promptEditor);
        };

        _codeBlocks.Add(item);

        if (focusNew)
        {
            SetActiveEditor(item.Editor);
            _pageScrollY = float.MaxValue;
        }
    }

    private void CommitBlocksToProject()
    {
        if (_codeBlocks.Count == 0)
        {
            ShowStatus("Add at least one code block first!");
            return;
        }

        int appliedCount = 0;
        var committedBlocks = new List<CodeBlockData>();

        foreach (var block in _codeBlocks)
        {
            block.Context.Code = block.Editor.Text;
            if (block.Modification.Apply(_state, block.Context))
            {
                appliedCount++;
                committedBlocks.Add(new CodeBlockData
                {
                    ActionType = block.Modification.DisplayName,
                    Context = new ModificationContext
                    {
                        Folder = block.Context.Folder,
                        FileName = block.Context.FileName,
                        ClassName = block.Context.ClassName,
                        MethodName = block.Context.MethodName,
                        Code = block.Context.Code
                    }
                });
            }
        }

        if (appliedCount > 0)
        {
            // Record the prompt + modification blocks
            _state.PromptLogs.Add(new PromptLogEntry
            {
                TimestampUtc = DateTime.UtcNow,
                Prompt = _promptEditor.Text,
                Blocks = committedBlocks
            });

            // Automatically save to "{ProjectName}.json"
            _state.SavePromptLogsToFile(_state.ProjectName);

            // Clear draft and return to ProjectViewPage
            _promptEditor.Text = "";
            _state.CurrentPrompt = "";
            _codeBlocks.Clear();
            _state.CodeBlocks.Clear();
            _pageScrollY = 0f;
            SetActiveEditor(_promptEditor);

            Manager.SwitchTo<ProjectViewPage>();
        }
        else
        {
            ShowStatus("Select a valid target for your code blocks!");
        }
    }


    private void ShowStatus(string message)
    {
        _statusBanner = message;
        _statusTimer = 3.5f;
    }

    private void SetActiveEditor(TextEditor target)
    {
        _promptEditor.IsFocused = (_promptEditor == target);
        foreach (var block in _codeBlocks)
        {
            block.Editor.IsFocused = (block.Editor == target);
        }
    }

    private bool IsAnyDropdownOpen()
    {
        return _addBlockDropdown.IsOpen ||
               _codeBlocks.Any(b => b.TypeDropdown.IsOpen || b.TargetDropdown.IsOpen || b.FolderDropdown.IsOpen);
    }

    private static float MeasureButtonWidth(string text)
    {
        return Raylib.MeasureText(text, Theme.FontSize) + HorizontalBtnPadding;
    }

    public override void Update(Rectangle bounds)
    {
        if (_statusTimer > 0f)
        {
            _statusTimer -= Raylib.GetFrameTime();
            if (_statusTimer <= 0f) _statusBanner = "";
        }

        Vector2 mousePos = Raylib.GetMousePosition();
        bool isPageHovered = Raylib.CheckCollisionPointRec(mousePos, bounds);
        float btnHeight = Theme.RowHeight;

        _totalContentHeight =
            (PromptBoxHeight + SectionGap) +
            _codeBlocks.Count * (btnHeight + ControlGap + CodeBoxHeight + SectionGap) +
            btnHeight + 8f;

        float maxScroll = Math.Max(0f, _totalContentHeight - bounds.Height);

        if (isPageHovered && !IsAnyDropdownOpen())
        {
            float wheel = Raylib.GetMouseWheelMove();
            if (wheel != 0 && !IsMouseOverFocusedEditor(mousePos))
            {
                _pageScrollY -= wheel * 45f;
            }
        }
        _pageScrollY = Math.Clamp(_pageScrollY, 0f, maxScroll);

        float contentWidth = bounds.Width - PageScrollbarWidth - 8f;
        float currentY = bounds.Y - _pageScrollY;

        // 1. Prompt Editor
        _promptEditor.Resize(new Rectangle(bounds.X, currentY, contentWidth, PromptBoxHeight));
        if (IsVisibleInPage(_promptEditor.Bounds, bounds) && !IsAnyDropdownOpen())
        {
            _promptEditor.Update();
        }
        currentY += PromptBoxHeight + SectionGap;

        // 2. Dynamic Code Blocks
        for (int i = 0; i < _codeBlocks.Count; i++)
        {
            var block = _codeBlocks[i];
            block.RefreshOptions(_state);

            float cursorX = bounds.X;

            // Action Type dropdown
            float typeBtnWidth = MeasureButtonWidth(block.TypeDropdown.TriggerButton.Text);
            block.TypeDropdown.TriggerButton.Bounds = new Rectangle(cursorX, currentY, typeBtnWidth, btnHeight);
            cursorX += typeBtnWidth + ControlGap;

            bool otherThanTypeOpen = _addBlockDropdown.IsOpen ||
                                     block.TargetDropdown.IsOpen ||
                                     block.FolderDropdown.IsOpen ||
                                     _codeBlocks.Any(b => b != block && (b.TypeDropdown.IsOpen || b.TargetDropdown.IsOpen || b.FolderDropdown.IsOpen));

            if ((IsVisibleInPage(block.TypeDropdown.TriggerButton.Bounds, bounds) || block.TypeDropdown.IsOpen) && !otherThanTypeOpen)
            {
                block.TypeDropdown.Update();
            }

            // Folder dropdown (driven by IModification.ShowFolderSelector)
            if (block.Modification.ShowFolderSelector && _state.ProjectFolders.Count > 1)
            {
                float folderBtnWidth = MeasureButtonWidth(block.FolderDropdown.TriggerButton.Text);
                block.FolderDropdown.TriggerButton.Bounds = new Rectangle(cursorX, currentY, folderBtnWidth, btnHeight);
                cursorX += folderBtnWidth + ControlGap;

                bool otherThanFolderOpen = _addBlockDropdown.IsOpen ||
                                           block.TypeDropdown.IsOpen ||
                                           block.TargetDropdown.IsOpen ||
                                           _codeBlocks.Any(b => b != block && (b.TypeDropdown.IsOpen || b.TargetDropdown.IsOpen || b.FolderDropdown.IsOpen));

                if ((IsVisibleInPage(block.FolderDropdown.TriggerButton.Bounds, bounds) || block.FolderDropdown.IsOpen) && !otherThanFolderOpen)
                {
                    block.FolderDropdown.Update();
                }
            }

            // Target dropdown
            float targetBtnWidth = MeasureButtonWidth(block.TargetDropdown.TriggerButton.Text);
            block.TargetDropdown.TriggerButton.Bounds = new Rectangle(cursorX, currentY, targetBtnWidth, btnHeight);

            bool otherThanTargetOpen = _addBlockDropdown.IsOpen ||
                                       block.TypeDropdown.IsOpen ||
                                       block.FolderDropdown.IsOpen ||
                                       _codeBlocks.Any(b => b != block && (b.TypeDropdown.IsOpen || b.TargetDropdown.IsOpen || b.FolderDropdown.IsOpen));

            if ((IsVisibleInPage(block.TargetDropdown.TriggerButton.Bounds, bounds) || block.TargetDropdown.IsOpen) && !otherThanTargetOpen)
            {
                block.TargetDropdown.Update();
            }

            // Remove button (far right)
            float removeBtnWidth = MeasureButtonWidth(block.RemoveButton.Text);
            block.RemoveButton.Bounds = new Rectangle(bounds.X + contentWidth - removeBtnWidth, currentY, removeBtnWidth, btnHeight);
            if (IsVisibleInPage(block.RemoveButton.Bounds, bounds) && !IsAnyDropdownOpen())
            {
                block.RemoveButton.Update();
            }

            currentY += btnHeight + ControlGap;

            // CodeEditor
            block.Editor.Resize(new Rectangle(bounds.X, currentY, contentWidth, CodeBoxHeight));
            if (IsVisibleInPage(block.Editor.Bounds, bounds) && !IsAnyDropdownOpen())
            {
                block.Editor.Update();
            }

            currentY += CodeBoxHeight + SectionGap;

            if (i >= _codeBlocks.Count || _codeBlocks[i] != block)
            {
                i--;
            }
        }

        // 3. Bottom Action Row
        bool anyBlockDropdownOpen = _codeBlocks.Any(b => b.TypeDropdown.IsOpen || b.TargetDropdown.IsOpen || b.FolderDropdown.IsOpen);
        float addBtnWidth = MeasureButtonWidth(_addBlockDropdown.TriggerButton.Text);
        _addBlockDropdown.TriggerButton.Bounds = new Rectangle(bounds.X, currentY, addBtnWidth, btnHeight);

        if ((IsVisibleInPage(_addBlockDropdown.TriggerButton.Bounds, bounds) || _addBlockDropdown.IsOpen) && !anyBlockDropdownOpen)
        {
            _addBlockDropdown.Update();
        }

        float addToProjWidth = MeasureButtonWidth(_addToProjectBtn.Text);
        _addToProjectBtn.Bounds = new Rectangle(bounds.X + contentWidth - addToProjWidth, currentY, addToProjWidth, btnHeight);

        if (IsVisibleInPage(_addToProjectBtn.Bounds, bounds) && !IsAnyDropdownOpen())
        {
            _addToProjectBtn.Update();
        }

        // Click-to-focus handling
        if (!IsAnyDropdownOpen() && Raylib.IsMouseButtonPressed(MouseButton.Left) && isPageHovered)
        {
            if (Raylib.CheckCollisionPointRec(mousePos, _promptEditor.Bounds))
            {
                SetActiveEditor(_promptEditor);
            }
            else
            {
                foreach (var block in _codeBlocks)
                {
                    if (Raylib.CheckCollisionPointRec(mousePos, block.Editor.Bounds))
                    {
                        SetActiveEditor(block.Editor);
                        break;
                    }
                }
            }
        }
    }

    public override void Draw(Rectangle bounds)
    {
        Raylib.BeginScissorMode((int)bounds.X, (int)bounds.Y, (int)bounds.Width, (int)bounds.Height);

        float btnHeight = Theme.RowHeight;
        float currentY = bounds.Y - _pageScrollY;

        // 1. Prompt Editor
        if (IsVisibleInPage(_promptEditor.Bounds, bounds))
        {
            _promptEditor.Draw();
            Raylib.BeginScissorMode((int)bounds.X, (int)bounds.Y, (int)bounds.Width, (int)bounds.Height);
        }
        currentY += PromptBoxHeight + SectionGap;

        // 2. Code Blocks
        foreach (var block in _codeBlocks)
        {
            if (IsVisibleInPage(block.TypeDropdown.TriggerButton.Bounds, bounds))
                block.TypeDropdown.DrawTrigger();

            if (block.Modification.ShowFolderSelector && _state.ProjectFolders.Count > 1 && IsVisibleInPage(block.FolderDropdown.TriggerButton.Bounds, bounds))
                block.FolderDropdown.DrawTrigger();

            if (IsVisibleInPage(block.TargetDropdown.TriggerButton.Bounds, bounds))
                block.TargetDropdown.DrawTrigger();

            if (IsVisibleInPage(block.RemoveButton.Bounds, bounds))
                block.RemoveButton.Draw();

            currentY += btnHeight + ControlGap;

            if (IsVisibleInPage(block.Editor.Bounds, bounds))
            {
                block.Editor.Draw();
                Raylib.BeginScissorMode((int)bounds.X, (int)bounds.Y, (int)bounds.Width, (int)bounds.Height);
            }

            currentY += CodeBoxHeight + SectionGap;
        }

        // 3. Bottom Action Row
        if (IsVisibleInPage(_addBlockDropdown.TriggerButton.Bounds, bounds))
            _addBlockDropdown.DrawTrigger();

        if (IsVisibleInPage(_addToProjectBtn.Bounds, bounds))
            _addToProjectBtn.Draw();

        Raylib.EndScissorMode();

        // 4. Page Scrollbar & Open Dropdown Menus
        DrawPageScrollbar(bounds);

        foreach (var block in _codeBlocks)
        {
            block.TypeDropdown.DrawMenu();
            if (block.Modification.ShowFolderSelector && _state.ProjectFolders.Count > 1)
                block.FolderDropdown.DrawMenu();
            block.TargetDropdown.DrawMenu();
        }
        _addBlockDropdown.DrawMenu();

        // 5. Status Toast
        if (!string.IsNullOrEmpty(_statusBanner))
        {
            int msgW = Raylib.MeasureText(_statusBanner, Theme.FontSize);
            float toastX = bounds.X + bounds.Width - msgW - 36f;
            float toastY = bounds.Y + 8f;

            Raylib.DrawRectangleRounded(new Rectangle(toastX, toastY, msgW + 24f, Theme.RowHeight), 0.2f, 6, new Color(36, 98, 58, 240));
            Raylib.DrawText(_statusBanner, (int)toastX + 12, (int)(toastY + (Theme.RowHeight - Theme.FontSize) / 2f), Theme.FontSize, Theme.TextPrimary);
        }
    }

    private void DrawPageScrollbar(Rectangle bounds)
    {
        if (_totalContentHeight <= bounds.Height) return;

        float trackX = bounds.X + bounds.Width - PageScrollbarWidth;
        float trackY = bounds.Y;
        float trackH = bounds.Height;

        Raylib.DrawRectangle((int)trackX, (int)trackY, PageScrollbarWidth, (int)trackH, new Color(32, 32, 35, 255));

        float thumbH = Math.Max(30f, (bounds.Height / _totalContentHeight) * trackH);
        float maxScroll = _totalContentHeight - bounds.Height;
        float ratio = Math.Clamp(_pageScrollY / maxScroll, 0f, 1f);
        float thumbY = trackY + ratio * (trackH - thumbH);

        Raylib.DrawRectangle((int)trackX, (int)thumbY, PageScrollbarWidth, (int)thumbH, new Color(95, 95, 100, 255));
    }

    private bool IsMouseOverFocusedEditor(Vector2 mousePos)
    {
        if (_promptEditor.IsFocused && Raylib.CheckCollisionPointRec(mousePos, _promptEditor.Bounds))
            return true;

        foreach (var block in _codeBlocks)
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
