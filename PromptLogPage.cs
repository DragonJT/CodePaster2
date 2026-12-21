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
        public List<DropdownMenu> SecondaryDropdowns { get; } = new();
        public CodeEditor Editor { get; }
        public Button RemoveButton { get; }

        private readonly Dictionary<string, DropdownMenu> _secondaryDropdownMap = new();
        private string _lastScannedCode = "";
        private string _lastProjectFingerprint = "";

        public CodeBlockItem(IModification modification, AppState state, ModificationContext? existingContext = null)
        {
            Modification = modification;
            Context = existingContext ?? new ModificationContext();

            // 1. Action Type Dropdown (built from discovered IModification classes)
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
                foreach (var sd in SecondaryDropdowns) sd.IsOpen = false;

                // Reset target selection when strategy changes
                Context.FileName = "";
                Context.ClassName = "";
                Context.MethodName = "";
                Context.MethodMappings.Clear();
                _secondaryDropdownMap.Clear();
                SecondaryDropdowns.Clear();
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

            // 3. Primary Target Dropdown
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

            if (Modification.ShowPrimaryTarget)
            {
                TargetDropdown.Options.Clear();
                TargetDropdown.Options.AddRange(Modification.GetTargetOptions(state, Editor.Text));

                if (Modification.TryAutoSelectTarget(state, Editor.Text, Context, out string autoLabel))
                {
                    TargetDropdown.TriggerButton.Text = autoLabel;
                }
            }

            // Sync secondary dropdowns (e.g., per-method target selectors in Replace Methods)
            var specs = Modification.GetSecondaryTargets(state, Context);
            SecondaryDropdowns.Clear();

            foreach (var spec in specs)
            {
                if (!_secondaryDropdownMap.TryGetValue(spec.Key, out var dropdown))
                {
                    string capturedKey = spec.Key;
                    dropdown = new DropdownMenu(new Rectangle(), spec.CurrentLabel, spec.Options);
                    dropdown.TriggerButton.NormalColor = Theme.ControlBg;
                    dropdown.TriggerButton.HoverColor = Theme.ControlHover;
                    dropdown.TriggerButton.TextColor = Theme.TextPrimary;

                    dropdown.OnOptionSelected += selected =>
                    {
                        Modification.OnSecondaryTargetSelected(state, capturedKey, selected, Context);
                        RefreshOptions(state, force: true);
                    };

                    _secondaryDropdownMap[spec.Key] = dropdown;
                }
                else
                {
                    dropdown.TriggerButton.Text = spec.CurrentLabel;
                    dropdown.Options.Clear();
                    dropdown.Options.AddRange(spec.Options);
                }

                SecondaryDropdowns.Add(dropdown);
            }
        }
    }

    private readonly AppState _state;
    private readonly TextEditor _promptEditor;
    private readonly List<CodeBlockItem> _codeBlocks = new();
    private readonly DropdownMenu _addBlockDropdown;
    private readonly Button _cancelBtn;
    private readonly Button _addToProjectBtn;
    private readonly VerticalScrollbar _pageScrollbar = new();

    private string _statusBanner = "";
    private float _statusTimer = 0f;

    private float _pageScrollY = 0f;
    private float _totalContentHeight = 0f;

    private float PromptLogBoxHeight => Theme.RowHeight + 12f;
    private const float CodeBoxHeight = 250f;
    private const float SectionGap = 24f;
    private const float ControlGap = 8f;
    private const float HeaderBottomGap = 14f;
    private const float HorizontalBtnPadding = 28f;
    private const int PageScrollbarWidth = VerticalScrollbar.DefaultWidth;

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

        _cancelBtn = new Button(new Rectangle(), "Cancel")
        {
            NormalColor = Theme.ControlBg,
            HoverColor = Theme.ControlHover
        };
        _cancelBtn.OnClick += () =>
        {
            _promptEditor.Text = "";
            _state.CurrentPrompt = "";
            _codeBlocks.Clear();
            _state.CodeBlocks.Clear();
            _pageScrollY = 0f;
            SetActiveEditor(_promptEditor);

            Manager.SwitchTo<ProjectViewPage>();
        };

        _addToProjectBtn = new Button(new Rectangle(), "Add to Project")
        {
            NormalColor = new Color(36, 98, 58, 255),
            HoverColor = new Color(46, 128, 75, 255)
        };
        _addToProjectBtn.OnClick += CommitBlocksToProject;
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
            if (item.Modification.ShowCodeEditor)
            {
                SetActiveEditor(item.Editor);
            }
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

        // 1. Snapshot existing files before applying changes
        var beforeSnapshot = _state.ProjectFiles.ToDictionary(
            f => f.FullPath,
            f => f.Code,
            StringComparer.OrdinalIgnoreCase
        );

        int appliedCount = 0;
        var committedBlocks = new List<CodeBlockData>();

        foreach (var block in _codeBlocks)
        {
            block.Context.Code = block.Modification.ShowCodeEditor ? block.Editor.Text : "";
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
                        Code = block.Context.Code,
                        MethodMappings = new Dictionary<string, string>(block.Context.MethodMappings)
                    }
                });
            }
        }

        if (appliedCount > 0)
        {
            // 2. Record PromptLog & auto-save
            _state.PromptLogs.Add(new PromptLogEntry
            {
                TimestampUtc = DateTime.UtcNow,
                Prompt = _promptEditor.Text,
                Blocks = committedBlocks
            });
            _state.SavePromptLogsToFile(_state.ProjectName);

            // 3. Build before/after diffs for added, modified, and deleted files
            _state.LastDiffs.Clear();
            var afterPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var file in _state.ProjectFiles)
            {
                afterPaths.Add(file.FullPath);
                bool existedBefore = beforeSnapshot.TryGetValue(file.FullPath, out string? oldCode);

                if (!existedBefore)
                {
                    _state.LastDiffs.Add(new FileDiffEntry
                    {
                        FullPath = file.FullPath,
                        IsNewFile = true,
                        OldCode = "",
                        NewCode = file.Code
                    });
                }
                else if (oldCode != file.Code)
                {
                    _state.LastDiffs.Add(new FileDiffEntry
                    {
                        FullPath = file.FullPath,
                        IsNewFile = false,
                        OldCode = oldCode ?? "",
                        NewCode = file.Code
                    });
                }
            }

            foreach (var kvp in beforeSnapshot)
            {
                if (!afterPaths.Contains(kvp.Key))
                {
                    _state.LastDiffs.Add(new FileDiffEntry
                    {
                        FullPath = kvp.Key,
                        IsNewFile = false,
                        OldCode = kvp.Value,
                        NewCode = ""
                    });
                }
            }

            // 4. Clear draft and navigate to DiffPage
            _promptEditor.Text = "";
            _state.CurrentPrompt = "";
            _codeBlocks.Clear();
            _state.CodeBlocks.Clear();
            _pageScrollY = 0f;
            SetActiveEditor(_promptEditor);

            Manager.SwitchTo<DiffPage>();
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
            block.Editor.IsFocused = (block.Editor == target && block.Modification.ShowCodeEditor);
        }
    }

    private bool IsAnyDropdownOpen()
    {
        return _addBlockDropdown.IsOpen ||
               _codeBlocks.Any(b =>
                   b.TypeDropdown.IsOpen ||
                   b.TargetDropdown.IsOpen ||
                   b.FolderDropdown.IsOpen ||
                   b.SecondaryDropdowns.Any(sd => sd.IsOpen));
    }

    private static float MeasureButtonWidth(string text)
    {
        return Raylib.MeasureText(text, Theme.FontSize) + HorizontalBtnPadding;
    }

    private float LayoutBlockToolbar(CodeBlockItem block, float startX, float startY, float contentWidth, float btnHeight)
    {
        float removeBtnWidth = MeasureButtonWidth(block.RemoveButton.Text);
        block.RemoveButton.Bounds = new Rectangle(startX + contentWidth - removeBtnWidth, startY, removeBtnWidth, btnHeight);

        float firstRowRightLimit = block.RemoveButton.Bounds.X - ControlGap;
        float fullRowRightLimit = startX + contentWidth;

        float cursorX = startX;
        float cursorY = startY;
        int rowIndex = 0;

        void PlaceDropdown(DropdownMenu dropdown)
        {
            float w = MeasureButtonWidth(dropdown.TriggerButton.Text);
            float limit = (rowIndex == 0) ? firstRowRightLimit : fullRowRightLimit;

            if (cursorX > startX && cursorX + w > limit)
            {
                rowIndex++;
                cursorX = startX;
                cursorY += btnHeight + ControlGap;
            }

            dropdown.TriggerButton.Bounds = new Rectangle(cursorX, cursorY, w, btnHeight);
            cursorX += w + ControlGap;
        }

        PlaceDropdown(block.TypeDropdown);

        if (block.Modification.ShowFolderSelector && _state.ProjectFolders.Count > 1)
        {
            PlaceDropdown(block.FolderDropdown);
        }

        if (block.Modification.ShowPrimaryTarget)
        {
            PlaceDropdown(block.TargetDropdown);
        }

        foreach (var secondary in block.SecondaryDropdowns)
        {
            PlaceDropdown(secondary);
        }

        return cursorY + btnHeight;
    }

    private static Rectangle GetScrollbarTrackBounds(Rectangle scrollBounds)
    {
        return new Rectangle(
            scrollBounds.X + scrollBounds.Width - PageScrollbarWidth,
            scrollBounds.Y,
            PageScrollbarWidth,
            scrollBounds.Height
        );
    }

    public override void Update(Rectangle bounds)
    {
        if (_statusTimer > 0f)
        {
            _statusTimer -= Raylib.GetFrameTime();
            if (_statusTimer <= 0f) _statusBanner = "";
        }

        Vector2 mousePos = Raylib.GetMousePosition();
        float btnHeight = Theme.RowHeight;
        float promptLogH = PromptLogBoxHeight;

        // 1. Fixed Top Action Bar (shares single line with centered ProjectName header)
        float cancelWidth = MeasureButtonWidth(_cancelBtn.Text);
        _cancelBtn.Bounds = new Rectangle(bounds.X, bounds.Y, cancelWidth, btnHeight);

        float addToProjWidth = MeasureButtonWidth(_addToProjectBtn.Text);
        _addToProjectBtn.Bounds = new Rectangle(bounds.X + bounds.Width - addToProjWidth, bounds.Y, addToProjWidth, btnHeight);

        if (!IsAnyDropdownOpen())
        {
            _cancelBtn.Update();
            _addToProjectBtn.Update();
        }

        // 2. Scrollable Viewport strictly below the header bar
        float scrollAreaY = bounds.Y + btnHeight + HeaderBottomGap;
        float scrollAreaH = Math.Max(100f, bounds.Height - btnHeight - HeaderBottomGap);
        Rectangle scrollBounds = new Rectangle(bounds.X, scrollAreaY, bounds.Width, scrollAreaH);

        bool isScrollAreaHovered = Raylib.CheckCollisionPointRec(mousePos, scrollBounds);
        float contentWidth = scrollBounds.Width - PageScrollbarWidth - 8f;

        // First pass: refresh options & calculate exact content height
        float measuredHeight = promptLogH + SectionGap;
        foreach (var block in _codeBlocks)
        {
            block.RefreshOptions(_state);
            float toolbarBottom = LayoutBlockToolbar(block, scrollBounds.X, 0f, contentWidth, btnHeight);
            float editorPart = block.Modification.ShowCodeEditor ? (ControlGap + CodeBoxHeight) : 0f;
            measuredHeight += toolbarBottom + editorPart + SectionGap;
        }
        measuredHeight += btnHeight + 8f;
        _totalContentHeight = measuredHeight;

        // Update thick draggable scrollbar + mouse wheel
        Rectangle trackBounds = GetScrollbarTrackBounds(scrollBounds);
        _pageScrollY = _pageScrollbar.Update(trackBounds, _pageScrollY, _totalContentHeight, scrollBounds.Height);

        float maxScroll = Math.Max(0f, _totalContentHeight - scrollBounds.Height);
        if (isScrollAreaHovered && !IsAnyDropdownOpen() && !_pageScrollbar.IsDragging)
        {
            float wheel = Raylib.GetMouseWheelMove();
            if (wheel != 0 && !IsMouseOverFocusedEditor(mousePos))
            {
                _pageScrollY -= wheel * 45f;
            }
        }
        _pageScrollY = Math.Clamp(_pageScrollY, 0f, maxScroll);

        float currentY = scrollBounds.Y - _pageScrollY;

        // 3. Single-Line PromptLog Name Box
        _promptEditor.Resize(new Rectangle(scrollBounds.X, currentY, contentWidth, promptLogH));
        if (IsVisibleInPage(_promptEditor.Bounds, scrollBounds) && !IsAnyDropdownOpen() && !_pageScrollbar.IsDragging)
        {
            _promptEditor.Update();

            if (_promptEditor.Text.Contains('\n'))
            {
                _promptEditor.Text = _promptEditor.Text.Replace("\n", "");
            }
        }
        currentY += promptLogH + SectionGap;

        // 4. Dynamic Code Blocks
        for (int i = 0; i < _codeBlocks.Count; i++)
        {
            var block = _codeBlocks[i];

            float toolbarBottomY = LayoutBlockToolbar(block, scrollBounds.X, currentY, contentWidth, btnHeight);

            bool IsOtherDropdownOpen(DropdownMenu current)
            {
                if (_addBlockDropdown.IsOpen) return true;
                foreach (var b in _codeBlocks)
                {
                    if (b.TypeDropdown != current && b.TypeDropdown.IsOpen) return true;
                    if (b.FolderDropdown != current && b.FolderDropdown.IsOpen) return true;
                    if (b.TargetDropdown != current && b.TargetDropdown.IsOpen) return true;
                    foreach (var sd in b.SecondaryDropdowns)
                    {
                        if (sd != current && sd.IsOpen) return true;
                    }
                }
                return false;
            }

            if ((IsVisibleInPage(block.TypeDropdown.TriggerButton.Bounds, scrollBounds) || block.TypeDropdown.IsOpen) &&
                !IsOtherDropdownOpen(block.TypeDropdown))
            {
                block.TypeDropdown.Update();
            }

            if (block.Modification.ShowFolderSelector && _state.ProjectFolders.Count > 1 &&
                (IsVisibleInPage(block.FolderDropdown.TriggerButton.Bounds, scrollBounds) || block.FolderDropdown.IsOpen) &&
                !IsOtherDropdownOpen(block.FolderDropdown))
            {
                block.FolderDropdown.Update();
            }

            if (block.Modification.ShowPrimaryTarget &&
                (IsVisibleInPage(block.TargetDropdown.TriggerButton.Bounds, scrollBounds) || block.TargetDropdown.IsOpen) &&
                !IsOtherDropdownOpen(block.TargetDropdown))
            {
                block.TargetDropdown.Update();
            }

            foreach (var secondary in block.SecondaryDropdowns.ToArray())
            {
                if ((IsVisibleInPage(secondary.TriggerButton.Bounds, scrollBounds) || secondary.IsOpen) &&
                    !IsOtherDropdownOpen(secondary))
                {
                    secondary.Update();
                }
            }

            if (IsVisibleInPage(block.RemoveButton.Bounds, scrollBounds) && !IsAnyDropdownOpen())
            {
                block.RemoveButton.Update();
            }

            if (block.Modification.ShowCodeEditor)
            {
                currentY = toolbarBottomY + ControlGap;

                block.Editor.Resize(new Rectangle(scrollBounds.X, currentY, contentWidth, CodeBoxHeight));
                if (IsVisibleInPage(block.Editor.Bounds, scrollBounds) && !IsAnyDropdownOpen() && !_pageScrollbar.IsDragging)
                {
                    block.Editor.Update();
                }

                currentY += CodeBoxHeight + SectionGap;
            }
            else
            {
                currentY = toolbarBottomY + SectionGap;
            }

            if (i >= _codeBlocks.Count || _codeBlocks[i] != block)
            {
                i--;
            }
        }

        // 5. "+ Add Code Block v" Button
        bool anyBlockDropdownOpen = _codeBlocks.Any(b =>
            b.TypeDropdown.IsOpen ||
            b.TargetDropdown.IsOpen ||
            b.FolderDropdown.IsOpen ||
            b.SecondaryDropdowns.Any(sd => sd.IsOpen));

        float addBtnWidth = MeasureButtonWidth(_addBlockDropdown.TriggerButton.Text);
        _addBlockDropdown.TriggerButton.Bounds = new Rectangle(scrollBounds.X, currentY, addBtnWidth, btnHeight);

        if ((IsVisibleInPage(_addBlockDropdown.TriggerButton.Bounds, scrollBounds) || _addBlockDropdown.IsOpen) && !anyBlockDropdownOpen)
        {
            _addBlockDropdown.Update();
        }

        // 6. Click-to-focus handling inside scrollBounds
        if (!IsAnyDropdownOpen() && !_pageScrollbar.IsDragging && Raylib.IsMouseButtonPressed(MouseButton.Left) && isScrollAreaHovered)
        {
            if (Raylib.CheckCollisionPointRec(mousePos, _promptEditor.Bounds))
            {
                SetActiveEditor(_promptEditor);
            }
            else
            {
                foreach (var block in _codeBlocks)
                {
                    if (block.Modification.ShowCodeEditor && Raylib.CheckCollisionPointRec(mousePos, block.Editor.Bounds))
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
        float btnHeight = Theme.RowHeight;
        float promptLogH = PromptLogBoxHeight;

        // 1. Draw Fixed Top Action Bar
        _cancelBtn.Draw();
        _addToProjectBtn.Draw();

        float scrollAreaY = bounds.Y + btnHeight + HeaderBottomGap;
        float scrollAreaH = Math.Max(100f, bounds.Height - btnHeight - HeaderBottomGap);
        Rectangle scrollBounds = new Rectangle(bounds.X, scrollAreaY, bounds.Width, scrollAreaH);

        // 2. Clip Scrollable Content below Header
        Raylib.BeginScissorMode((int)scrollBounds.X, (int)scrollBounds.Y, (int)scrollBounds.Width, (int)scrollBounds.Height);

        float contentWidth = scrollBounds.Width - PageScrollbarWidth - 8f;
        float currentY = scrollBounds.Y - _pageScrollY;

        if (IsVisibleInPage(_promptEditor.Bounds, scrollBounds))
        {
            _promptEditor.Draw();
            Raylib.BeginScissorMode((int)scrollBounds.X, (int)scrollBounds.Y, (int)scrollBounds.Width, (int)scrollBounds.Height);
        }
        currentY += promptLogH + SectionGap;

        foreach (var block in _codeBlocks)
        {
            float toolbarBottomY = LayoutBlockToolbar(block, scrollBounds.X, currentY, contentWidth, btnHeight);

            if (IsVisibleInPage(block.TypeDropdown.TriggerButton.Bounds, scrollBounds))
                block.TypeDropdown.DrawTrigger();

            if (block.Modification.ShowFolderSelector && _state.ProjectFolders.Count > 1 &&
                IsVisibleInPage(block.FolderDropdown.TriggerButton.Bounds, scrollBounds))
                block.FolderDropdown.DrawTrigger();

            if (block.Modification.ShowPrimaryTarget &&
                IsVisibleInPage(block.TargetDropdown.TriggerButton.Bounds, scrollBounds))
                block.TargetDropdown.DrawTrigger();

            foreach (var secondary in block.SecondaryDropdowns)
            {
                if (IsVisibleInPage(secondary.TriggerButton.Bounds, scrollBounds))
                    secondary.DrawTrigger();
            }

            if (IsVisibleInPage(block.RemoveButton.Bounds, scrollBounds))
                block.RemoveButton.Draw();

            if (block.Modification.ShowCodeEditor)
            {
                currentY = toolbarBottomY + ControlGap;

                if (IsVisibleInPage(block.Editor.Bounds, scrollBounds))
                {
                    block.Editor.Draw();
                    Raylib.BeginScissorMode((int)scrollBounds.X, (int)scrollBounds.Y, (int)scrollBounds.Width, (int)scrollBounds.Height);
                }

                currentY += CodeBoxHeight + SectionGap;
            }
            else
            {
                currentY = toolbarBottomY + SectionGap;
            }
        }

        if (IsVisibleInPage(_addBlockDropdown.TriggerButton.Bounds, scrollBounds))
            _addBlockDropdown.DrawTrigger();

        Raylib.EndScissorMode();

        // 3. Draw Thick Draggable Page Scrollbar & All Open Dropdown Menus ON TOP
        _pageScrollbar.Draw(GetScrollbarTrackBounds(scrollBounds), _pageScrollY, _totalContentHeight, scrollBounds.Height);

        foreach (var block in _codeBlocks)
        {
            block.TypeDropdown.DrawMenu();
            if (block.Modification.ShowFolderSelector && _state.ProjectFolders.Count > 1)
                block.FolderDropdown.DrawMenu();
            if (block.Modification.ShowPrimaryTarget)
                block.TargetDropdown.DrawMenu();
            foreach (var secondary in block.SecondaryDropdowns)
                secondary.DrawMenu();
        }
        _addBlockDropdown.DrawMenu();

        // 4. Status Toast
        if (!string.IsNullOrEmpty(_statusBanner))
        {
            int msgW = Raylib.MeasureText(_statusBanner, Theme.FontSize);
            float toastX = scrollBounds.X + scrollBounds.Width - msgW - 36f;
            float toastY = scrollBounds.Y + 8f;

            Raylib.DrawRectangleRounded(new Rectangle(toastX, toastY, msgW + 24f, Theme.RowHeight), 0.2f, 6, new Color(36, 98, 58, 240));
            Raylib.DrawText(_statusBanner, (int)toastX + 12, (int)(toastY + (Theme.RowHeight - Theme.FontSize) / 2f), Theme.FontSize, Theme.TextPrimary);
        }
    }

    private bool IsMouseOverFocusedEditor(Vector2 mousePos)
    {
        if (_promptEditor.IsFocused && Raylib.CheckCollisionPointRec(mousePos, _promptEditor.Bounds))
            return true;

        foreach (var block in _codeBlocks)
        {
            if (block.Modification.ShowCodeEditor && block.Editor.IsFocused && Raylib.CheckCollisionPointRec(mousePos, block.Editor.Bounds))
                return true;
        }

        return false;
    }

    private static bool IsVisibleInPage(Rectangle item, Rectangle pageBounds)
    {
        return item.Y + item.Height >= pageBounds.Y && item.Y <= pageBounds.Y + pageBounds.Height;
    }
}
