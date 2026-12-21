using System;
using System.Collections.Generic;
using System.Linq;

// 1. NEW FILE
public class NewFileModification : IModification
{
    public string DisplayName => "New File";
    public int Order => 1;
    public bool ShowFolderSelector => true;
    public string TargetPlaceholder => "Select File v";
    public bool ShowPrimaryTarget => true;

    public List<string> GetTargetOptions(AppState state, string snippetCode)
    {
        var files = CodeParser.GetFileNamesFromTypes(snippetCode);
        return files.Count > 0 ? files : new List<string> { "(No classes found)" };
    }

    public bool TryAutoSelectTarget(AppState state, string snippetCode, ModificationContext context, out string displayLabel)
    {
        var files = CodeParser.GetFileNamesFromTypes(snippetCode);
        if (files.Count > 0 && (string.IsNullOrEmpty(context.FileName) || !files.Contains(context.FileName)))
        {
            context.FileName = files[0];
            displayLabel = $"{context.FileName} v";
            return true;
        }
        displayLabel = "";
        return false;
    }

    public void OnTargetSelected(AppState state, string selectedOption, ModificationContext context, out string displayLabel)
    {
        context.FileName = selectedOption;
        displayLabel = $"{selectedOption} v";
    }

    public bool Apply(AppState state, ModificationContext context)
    {
        if (string.IsNullOrWhiteSpace(context.FileName)) return false;
        state.AddOrUpdateFile(context.Folder, context.FileName, context.Code);
        return true;
    }
}

// 2. REPLACE FILE
public class ReplaceFileModification : IModification
{
    public string DisplayName => "Replace File";
    public int Order => 2;
    public bool ShowFolderSelector => false;
    public string TargetPlaceholder => "Select File v";
    public bool ShowPrimaryTarget => true;

    public List<string> GetTargetOptions(AppState state, string snippetCode)
    {
        if (state.ProjectFiles.Count == 0)
            return new List<string> { "(No project files)" };

        return state.ProjectFiles.Select(f => f.FullPath).ToList();
    }

    public bool TryAutoSelectTarget(AppState state, string snippetCode, ModificationContext context, out string displayLabel)
    {
        if (string.IsNullOrEmpty(context.FileName))
        {
            foreach (string candidate in CodeParser.GetFileNamesFromTypes(snippetCode))
            {
                var match = state.ProjectFiles.FirstOrDefault(f =>
                    f.FileName.Equals(candidate, StringComparison.OrdinalIgnoreCase));

                if (match != null)
                {
                    context.Folder = match.Folder;
                    context.FileName = match.FileName;
                    displayLabel = $"{match.FullPath} v";
                    return true;
                }
            }
        }
        displayLabel = "";
        return false;
    }

    public void OnTargetSelected(AppState state, string selectedOption, ModificationContext context, out string displayLabel)
    {
        var match = state.ProjectFiles.FirstOrDefault(f =>
            f.FullPath.Equals(selectedOption, StringComparison.OrdinalIgnoreCase));

        if (match != null)
        {
            context.Folder = match.Folder;
            context.FileName = match.FileName;
            displayLabel = $"{match.FullPath} v";
            return;
        }
        displayLabel = TargetPlaceholder;
    }

    public bool Apply(AppState state, ModificationContext context)
    {
        if (string.IsNullOrWhiteSpace(context.FileName)) return false;
        state.AddOrUpdateFile(context.Folder, context.FileName, context.Code);
        return true;
    }
}

// 3. INSERT METHOD
public class InsertMethodModification : IModification
{
    public string DisplayName => "Insert Method";
    public int Order => 3;
    public bool ShowFolderSelector => false;
    public string TargetPlaceholder => "Select Class v";
    public bool ShowPrimaryTarget => true;

    private static List<(string ClassName, InMemoryProjectFile File, string Label)> GetClasses(AppState state)
    {
        var list = new List<(string, InMemoryProjectFile, string)>();
        foreach (var file in state.ProjectFiles)
        {
            foreach (string cls in CodeParser.GetTypeNames(file.Code))
            {
                list.Add((cls, file, $"{cls} ({file.FullPath})"));
            }
        }
        return list;
    }

    public List<string> GetTargetOptions(AppState state, string snippetCode)
    {
        var classes = GetClasses(state);
        if (classes.Count == 0)
            return new List<string> { "(No classes in project)" };

        return classes.Select(c => c.Label).ToList();
    }

    public bool TryAutoSelectTarget(AppState state, string snippetCode, ModificationContext context, out string displayLabel)
    {
        if (string.IsNullOrEmpty(context.ClassName))
        {
            var classes = GetClasses(state);
            foreach (string snippetClass in CodeParser.GetTypeNames(snippetCode))
            {
                var match = classes.FirstOrDefault(c =>
                    c.ClassName.Equals(snippetClass, StringComparison.OrdinalIgnoreCase));

                if (match.File != null)
                {
                    context.Folder = match.File.Folder;
                    context.FileName = match.File.FileName;
                    context.ClassName = match.ClassName;
                    displayLabel = $"{match.Label} v";
                    return true;
                }
            }
        }
        displayLabel = "";
        return false;
    }

    public void OnTargetSelected(AppState state, string selectedOption, ModificationContext context, out string displayLabel)
    {
        var match = GetClasses(state).FirstOrDefault(c =>
            c.Label.Equals(selectedOption, StringComparison.OrdinalIgnoreCase));

        if (match.File != null)
        {
            context.Folder = match.File.Folder;
            context.FileName = match.File.FileName;
            context.ClassName = match.ClassName;
            displayLabel = $"{match.Label} v";
            return;
        }
        displayLabel = TargetPlaceholder;
    }

    public bool Apply(AppState state, ModificationContext context)
    {
        if (string.IsNullOrWhiteSpace(context.FileName) || string.IsNullOrWhiteSpace(context.ClassName))
            return false;

        var existingFile = state.ProjectFiles.FirstOrDefault(f =>
            f.Folder == context.Folder && f.FileName == context.FileName);

        if (existingFile == null) return false;

        existingFile.Code = CodeParser.InsertMembersIntoType(existingFile.Code, context.ClassName, context.Code);
        return true;
    }
}

// 4. REPLACE METHODS (supports replacing 1 or multiple methods across project classes)
public class ReplaceMethodsModification : IModification
{
    public string DisplayName => "Replace Methods";
    public int Order => 4;
    public bool ShowFolderSelector => false;
    public bool ShowPrimaryTarget => false;
    public string TargetPlaceholder => "Select Method v";

    public List<string> GetTargetOptions(AppState state, string snippetCode) => new();

    public bool TryAutoSelectTarget(AppState state, string snippetCode, ModificationContext context, out string displayLabel)
    {
        displayLabel = "";
        return false;
    }

    public void OnTargetSelected(AppState state, string selectedOption, ModificationContext context, out string displayLabel)
    {
        displayLabel = "";
    }

    public List<SecondaryTargetSpec> GetSecondaryTargets(AppState state, ModificationContext context)
    {
        var specs = new List<SecondaryTargetSpec>();
        var snippetMethods = CodeParser.GetMethodNamesFromSnippet(context.Code);
        var projectMethods = CodeParser.GetAllProjectMethods(state);

        List<string> options = projectMethods.Count == 0
            ? new List<string> { "(No methods in project)" }
            : projectMethods.Select(m => m.DisplayLabel).ToList();

        // Remove keys for methods no longer present in the snippet
        var staleKeys = context.MethodMappings.Keys
            .Where(k => !snippetMethods.Contains(k, StringComparer.Ordinal))
            .ToList();
        foreach (string key in staleKeys)
            context.MethodMappings.Remove(key);

        foreach (string methodName in snippetMethods)
        {
            context.MethodMappings.TryGetValue(methodName, out string? mappedLabel);

            // Auto-match by method name if nothing valid is selected yet
            if (string.IsNullOrWhiteSpace(mappedLabel) || !options.Contains(mappedLabel))
            {
                var autoMatch = projectMethods.FirstOrDefault(pm =>
                    pm.MethodName.Equals(methodName, StringComparison.OrdinalIgnoreCase));

                mappedLabel = autoMatch != null ? autoMatch.DisplayLabel : "";
                context.MethodMappings[methodName] = mappedLabel;
            }

            string buttonLabel = string.IsNullOrEmpty(mappedLabel)
                ? $"{methodName} -> Select v"
                : $"{mappedLabel} v";

            specs.Add(new SecondaryTargetSpec
            {
                Key = methodName,
                CurrentLabel = buttonLabel,
                Options = options
            });
        }

        return specs;
    }

    public void OnSecondaryTargetSelected(AppState state, string key, string selectedOption, ModificationContext context)
    {
        if (selectedOption.StartsWith("(")) return;
        context.MethodMappings[key] = selectedOption;
    }

    public bool Apply(AppState state, ModificationContext context)
    {
        // Ensure MethodMappings is populated even if Apply is called directly
        if (context.MethodMappings.Count == 0)
        {
            GetSecondaryTargets(state, context);
        }

        var projectMethods = CodeParser.GetAllProjectMethods(state);
        if (projectMethods.Count == 0 || context.MethodMappings.Count == 0)
            return false;

        var replacementsByFile = new Dictionary<InMemoryProjectFile, List<(string SnippetMethod, string TargetClass, string TargetMethod)>>();

        foreach (var kvp in context.MethodMappings)
        {
            string snippetMethodName = kvp.Key;
            string selectedTargetLabel = kvp.Value;

            if (string.IsNullOrWhiteSpace(selectedTargetLabel)) continue;

            var targetInfo = projectMethods.FirstOrDefault(pm =>
                pm.DisplayLabel.Equals(selectedTargetLabel, StringComparison.OrdinalIgnoreCase));

            if (targetInfo == null) continue;

            if (!replacementsByFile.TryGetValue(targetInfo.File, out var list))
            {
                list = new List<(string, string, string)>();
                replacementsByFile[targetInfo.File] = list;
            }

            list.Add((snippetMethodName, targetInfo.ClassName, targetInfo.MethodName));
        }

        if (replacementsByFile.Count == 0)
            return false;

        foreach (var (file, replacements) in replacementsByFile)
        {
            file.Code = CodeParser.ReplaceMultipleMethodsInFile(file.Code, context.Code, replacements);
        }

        return true;
    }
}

// 6. ADD ATTRIBUTE
public class AddAttributeModification : IModification
{
    public string DisplayName => "Add Attribute";
    public int Order => 6;
    public bool ShowFolderSelector => false;
    public string TargetPlaceholder => "Select Class v";
    public bool ShowPrimaryTarget => true;

    private static List<(string ClassName, InMemoryProjectFile File, string Label)> GetClasses(AppState state)
    {
        var list = new List<(string, InMemoryProjectFile, string)>();
        foreach (var file in state.ProjectFiles)
        {
            foreach (string cls in CodeParser.GetTypeNames(file.Code))
            {
                list.Add((cls, file, $"{cls} ({file.FullPath})"));
            }
        }
        return list;
    }

    public List<string> GetTargetOptions(AppState state, string snippetCode)
    {
        var classes = GetClasses(state);
        if (classes.Count == 0)
            return new List<string> { "(No classes in project)" };

        return classes.Select(c => c.Label).ToList();
    }

    public bool TryAutoSelectTarget(AppState state, string snippetCode, ModificationContext context, out string displayLabel)
    {
        // Auto-select if there is only 1 class in the project and none is selected yet
        if (string.IsNullOrEmpty(context.ClassName))
        {
            var classes = GetClasses(state);
            if (classes.Count == 1)
            {
                var onlyClass = classes[0];
                context.Folder = onlyClass.File.Folder;
                context.FileName = onlyClass.File.FileName;
                context.ClassName = onlyClass.ClassName;
                displayLabel = $"{onlyClass.Label} v";
                return true;
            }
        }

        displayLabel = "";
        return false;
    }

    public void OnTargetSelected(AppState state, string selectedOption, ModificationContext context, out string displayLabel)
    {
        var match = GetClasses(state).FirstOrDefault(c =>
            c.Label.Equals(selectedOption, StringComparison.OrdinalIgnoreCase));

        if (match.File != null)
        {
            context.Folder = match.File.Folder;
            context.FileName = match.File.FileName;
            context.ClassName = match.ClassName;
            displayLabel = $"{match.Label} v";
            return;
        }
        displayLabel = TargetPlaceholder;
    }

    public bool Apply(AppState state, ModificationContext context)
    {
        if (string.IsNullOrWhiteSpace(context.FileName) || string.IsNullOrWhiteSpace(context.ClassName))
            return false;

        var existingFile = state.ProjectFiles.FirstOrDefault(f =>
            f.Folder == context.Folder && f.FileName == context.FileName);

        if (existingFile == null) return false;

        existingFile.Code = CodeParser.AddAttributesToType(existingFile.Code, context.ClassName, context.Code);
        return true;
    }
}

// 7. REPLACE BODY (displays matching Class.Method() targets and replaces the matching block body)
public class ReplaceBodyModification : IModification
{
    public string DisplayName => "Replace Body";
    public int Order => 7;
    public bool ShowFolderSelector => false;
    public string TargetPlaceholder => "Select Method v";
    public bool ShowPrimaryTarget => true;

    public List<string> GetTargetOptions(AppState state, string snippetCode)
    {
        if (state.ProjectFiles.Count == 0)
            return new List<string> { "(No project files)" };

        var matches = CodeParser.FindMatchingMethodsForBlock(state, snippetCode);
        if (matches.Count == 0)
            return new List<string> { "(No matching blocks found)" };

        return matches.Select(m => m.DisplayLabel).ToList();
    }

    public bool TryAutoSelectTarget(AppState state, string snippetCode, ModificationContext context, out string displayLabel)
    {
        var matches = CodeParser.FindMatchingMethodsForBlock(state, snippetCode);

        // Keep existing selection valid if it still matches
        if (!string.IsNullOrEmpty(context.MethodName))
        {
            var stillValid = matches.FirstOrDefault(m =>
                m.File.Folder == context.Folder &&
                m.File.FileName == context.FileName &&
                m.ClassName == context.ClassName &&
                m.MethodName == context.MethodName);

            if (stillValid != null)
            {
                displayLabel = $"{stillValid.DisplayLabel} v";
                return true;
            }
        }

        // Auto-select when there is an unambiguous single match across the entire project
        if (matches.Count == 1)
        {
            var single = matches[0];
            context.Folder = single.File.Folder;
            context.FileName = single.File.FileName;
            context.ClassName = single.ClassName;
            context.MethodName = single.MethodName;
            displayLabel = $"{single.DisplayLabel} v";
            return true;
        }

        // Reset if multiple matches exist (so the user picks the right Class.Method) or 0 matches exist
        context.FileName = "";
        context.ClassName = "";
        context.MethodName = "";
        displayLabel = TargetPlaceholder;
        return true;
    }

    public void OnTargetSelected(AppState state, string selectedOption, ModificationContext context, out string displayLabel)
    {
        var match = CodeParser.FindMatchingMethodsForBlock(state, context.Code)
            .FirstOrDefault(m => m.DisplayLabel.Equals(selectedOption, StringComparison.OrdinalIgnoreCase));

        if (match != null)
        {
            context.Folder = match.File.Folder;
            context.FileName = match.File.FileName;
            context.ClassName = match.ClassName;
            context.MethodName = match.MethodName;
            displayLabel = $"{match.DisplayLabel} v";
            return;
        }

        displayLabel = TargetPlaceholder;
    }

    public bool Apply(AppState state, ModificationContext context)
    {
        if (string.IsNullOrWhiteSpace(context.FileName) || string.IsNullOrWhiteSpace(context.MethodName))
            return false;

        var existingFile = state.ProjectFiles.FirstOrDefault(f =>
            f.Folder == context.Folder && f.FileName == context.FileName);

        if (existingFile == null) return false;

        existingFile.Code = CodeParser.ReplaceBlockBodyInFile(
            existingFile.Code,
            context.Code,
            context.MethodName
        );
        return true;
    }
}

// 8. DELETE FILE
public class DeleteFileModification : IModification
{
    public string DisplayName => "Delete File";
    public int Order => 8;
    public bool ShowFolderSelector => false;
    public bool ShowPrimaryTarget => true;
    public bool ShowCodeEditor => false;
    public string TargetPlaceholder => "Select File to Delete v";

    public List<string> GetTargetOptions(AppState state, string snippetCode)
    {
        if (state.ProjectFiles.Count == 0)
            return new List<string> { "(No project files)" };

        return state.ProjectFiles.Select(f => f.FullPath).ToList();
    }

    public bool TryAutoSelectTarget(AppState state, string snippetCode, ModificationContext context, out string displayLabel)
    {
        // Keep existing selection valid if it still exists
        if (!string.IsNullOrEmpty(context.FileName))
        {
            var existing = state.ProjectFiles.FirstOrDefault(f =>
                f.Folder == context.Folder && f.FileName == context.FileName);

            if (existing != null)
            {
                displayLabel = $"{existing.FullPath} v";
                return true;
            }
        }

        displayLabel = "";
        return false;
    }

    public void OnTargetSelected(AppState state, string selectedOption, ModificationContext context, out string displayLabel)
    {
        var match = state.ProjectFiles.FirstOrDefault(f =>
            f.FullPath.Equals(selectedOption, StringComparison.OrdinalIgnoreCase));

        if (match != null)
        {
            context.Folder = match.Folder;
            context.FileName = match.FileName;
            displayLabel = $"{match.FullPath} v";
            return;
        }

        displayLabel = TargetPlaceholder;
    }

    public bool Apply(AppState state, ModificationContext context)
    {
        if (string.IsNullOrWhiteSpace(context.FileName)) return false;

        int removedCount = state.ProjectFiles.RemoveAll(f =>
            f.Folder == context.Folder && f.FileName == context.FileName);

        return removedCount > 0;
    }
}

// 9. CLEAR ALL FILES (wipes all current project files and subfolders to start fresh)
public class ClearAllFilesModification : IModification
{
    public string DisplayName => "Clear All Files";
    public int Order => 9;
    public bool ShowFolderSelector => false;
    public bool ShowPrimaryTarget => false;
    public bool ShowCodeEditor => false;
    public string TargetPlaceholder => "";

    public List<string> GetTargetOptions(AppState state, string snippetCode) => new();

    public bool TryAutoSelectTarget(AppState state, string snippetCode, ModificationContext context, out string displayLabel)
    {
        displayLabel = "";
        return false;
    }

    public void OnTargetSelected(AppState state, string selectedOption, ModificationContext context, out string displayLabel)
    {
        displayLabel = "";
    }

    public bool Apply(AppState state, ModificationContext context)
    {
        state.ProjectFiles.Clear();
        state.ProjectFolders.Clear();
        state.ProjectFolders.Add("");
        return true;
    }
}
