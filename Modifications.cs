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

// 4. REPLACE METHOD
public class ReplaceMethodModification : IModification
{
    public string DisplayName => "Replace Method";
    public int Order => 4;
    public bool ShowFolderSelector => false;
    public string TargetPlaceholder => "Select Method v";

    public List<string> GetTargetOptions(AppState state, string snippetCode)
    {
        var methods = CodeParser.GetAllProjectMethods(state);
        if (methods.Count == 0)
            return new List<string> { "(No methods in project)" };

        return methods.Select(m => m.DisplayLabel).ToList();
    }

    public bool TryAutoSelectTarget(AppState state, string snippetCode, ModificationContext context, out string displayLabel)
    {
        if (string.IsNullOrEmpty(context.MethodName))
        {
            var projectMethods = CodeParser.GetAllProjectMethods(state);
            foreach (string snippetMethod in CodeParser.GetMethodNamesFromSnippet(snippetCode))
            {
                var match = projectMethods.FirstOrDefault(m =>
                    m.MethodName.Equals(snippetMethod, StringComparison.OrdinalIgnoreCase));

                if (match != null)
                {
                    context.Folder = match.File.Folder;
                    context.FileName = match.File.FileName;
                    context.ClassName = match.ClassName;
                    context.MethodName = match.MethodName;
                    displayLabel = $"{match.DisplayLabel} v";
                    return true;
                }
            }
        }
        displayLabel = "";
        return false;
    }

    public void OnTargetSelected(AppState state, string selectedOption, ModificationContext context, out string displayLabel)
    {
        var match = CodeParser.GetAllProjectMethods(state).FirstOrDefault(m =>
            m.DisplayLabel.Equals(selectedOption, StringComparison.OrdinalIgnoreCase));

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
        if (string.IsNullOrWhiteSpace(context.FileName) ||
            string.IsNullOrWhiteSpace(context.ClassName) ||
            string.IsNullOrWhiteSpace(context.MethodName))
            return false;

        var existingFile = state.ProjectFiles.FirstOrDefault(f =>
            f.Folder == context.Folder && f.FileName == context.FileName);

        if (existingFile == null) return false;

        existingFile.Code = CodeParser.ReplaceMethodInType(
            existingFile.Code,
            context.ClassName,
            context.MethodName,
            context.Code
        );
        return true;
    }
}

// 5. ADD USING
public class AddUsingModification : IModification
{
    public string DisplayName => "Add Using";
    public int Order => 5;
    public bool ShowFolderSelector => false;
    public string TargetPlaceholder => "Select File v";

    public List<string> GetTargetOptions(AppState state, string snippetCode)
    {
        if (state.ProjectFiles.Count == 0)
            return new List<string> { "(No project files)" };

        return state.ProjectFiles.Select(f => f.FullPath).ToList();
    }

    public bool TryAutoSelectTarget(AppState state, string snippetCode, ModificationContext context, out string displayLabel)
    {
        // Auto-select if there is only 1 file in the project and nothing is chosen yet
        if (string.IsNullOrEmpty(context.FileName) && state.ProjectFiles.Count == 1)
        {
            var onlyFile = state.ProjectFiles[0];
            context.Folder = onlyFile.Folder;
            context.FileName = onlyFile.FileName;
            displayLabel = $"{onlyFile.FullPath} v";
            return true;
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

        var existingFile = state.ProjectFiles.FirstOrDefault(f =>
            f.Folder == context.Folder && f.FileName == context.FileName);

        if (existingFile == null) return false;

        existingFile.Code = CodeParser.AddUsingsToFile(existingFile.Code, context.Code);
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
