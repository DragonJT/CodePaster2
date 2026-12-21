using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

public class FileDiffEntry
{
    public string FullPath { get; set; } = "";
    public bool IsNewFile { get; set; }
    public string OldCode { get; set; } = "";
    public string NewCode { get; set; } = "";
}

public class InMemoryProjectFile
{
    public string Folder { get; set; } = "";
    public string FileName { get; set; } = "";
    public string Code { get; set; } = "";

    public string FullPath => string.IsNullOrEmpty(Folder) ? FileName : $"{Folder}/{FileName}";
}

public class CodeBlockData
{
    public string ActionType { get; set; } = "New File";
    public ModificationContext Context { get; set; } = new();
}

public class PromptLogEntry
{
    public DateTime TimestampUtc { get; set; } = DateTime.UtcNow;
    public string Prompt { get; set; } = "";
    public List<CodeBlockData> Blocks { get; set; } = new();
}

public class SavedProjectFile
{
    public string ProjectName { get; set; } = "MyProject";
    public List<PromptLogEntry> PromptLogs { get; set; } = new();
}

public class AppState
{
    public const string SavesDirectory = "Saves";

    public string ProjectName { get; set; } = "MyProject";
    public List<string> ProjectFolders { get; } = new() { "" };
    public List<InMemoryProjectFile> ProjectFiles { get; } = new();

    // Event-sourced history: only PromptLogs are saved to disk
    public List<PromptLogEntry> PromptLogs { get; } = new();

    // Active draft in PromptLogPage
    public string CurrentPrompt { get; set; } = "";
    public List<CodeBlockData> CodeBlocks { get; } = new();

    [System.Text.Json.Serialization.JsonIgnore]
    public PromptLogEntry? SelectedLogToView { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public List<FileDiffEntry> LastDiffs { get; } = new();

    public void RemovePromptLogAndRebuild(PromptLogEntry entry)
    {
        if (PromptLogs.Remove(entry))
        {
            RebuildProjectFromLogs();
            SavePromptLogsToFile(ProjectName);
        }
    }

    public static string GetSavesFolder()
    {
        string dir = Path.Combine(Directory.GetCurrentDirectory(), "Saves");
        Directory.CreateDirectory(dir);
        return dir;
    }

    public void SavePromptLogsToFile(string projectName)
    {
        ProjectName = string.IsNullOrWhiteSpace(projectName) ? "MyProject" : projectName.Trim();

        foreach (char c in Path.GetInvalidFileNameChars())
            ProjectName = ProjectName.Replace(c, '_');

        var payload = new SavedProjectFile
        {
            ProjectName = ProjectName,
            PromptLogs = PromptLogs
        };

        string filePath = Path.Combine(GetSavesFolder(), $"{ProjectName}.json");
        string json = JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(filePath, json);
    }

    public void LoadAndGenerateFromLogs(string filePath)
    {
        if (!File.Exists(filePath)) return;

        string json = File.ReadAllText(filePath);
        var loaded = JsonSerializer.Deserialize<SavedProjectFile>(json);
        if (loaded == null) return;

        ProjectName = loaded.ProjectName;
        PromptLogs.Clear();
        PromptLogs.AddRange(loaded.PromptLogs);

        RebuildProjectFromLogs();
    }

    public void AddOrUpdateFile(string folder, string fileName, string code)
    {
        if (!string.IsNullOrEmpty(folder) && !ProjectFolders.Contains(folder))
        {
            ProjectFolders.Add(folder);
        }

        var existing = ProjectFiles.FirstOrDefault(f =>
            f.Folder == folder && f.FileName == fileName);

        if (existing != null)
        {
            existing.Code = code;
        }
        else
        {
            ProjectFiles.Add(new InMemoryProjectFile
            {
                Folder = folder,
                FileName = fileName,
                Code = code
            });
        }
    }

    public void RollbackLastLogToDraft()
    {
        if (PromptLogs.Count == 0) return;

        PromptLogEntry lastEntry = PromptLogs[^1];
        PromptLogs.RemoveAt(PromptLogs.Count - 1);

        // Restore the prompt text and code blocks back into the active draft
        CurrentPrompt = lastEntry.Prompt;
        CodeBlocks.Clear();
        foreach (var block in lastEntry.Blocks)
        {
            CodeBlocks.Add(new CodeBlockData
            {
                ActionType = block.ActionType,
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

        // Reconstruct the project from the remaining logs and update the save file
        RebuildProjectFromLogs();
        SavePromptLogsToFile(ProjectName);
    }

    /// <summary>
    /// Reconstructs all ProjectFiles and ProjectFolders solely by replaying PromptLogs through IModification strategies.
    /// </summary>
    public void RebuildProjectFromLogs()
    {
        ProjectFolders.Clear();
        ProjectFolders.Add("");
        ProjectFiles.Clear();

        var modTypes = AppDomain.CurrentDomain.GetAssemblies()
            .SelectMany(a =>
            {
                try { return a.GetTypes(); }
                catch { return Array.Empty<Type>(); }
            })
            .Where(t => typeof(IModification).IsAssignableFrom(t) && !t.IsInterface && !t.IsAbstract)
            .Select(t => (IModification)Activator.CreateInstance(t)!)
            .ToDictionary(m => m.DisplayName, m => m.GetType(), StringComparer.OrdinalIgnoreCase);

        foreach (var log in PromptLogs)
        {
            foreach (var block in log.Blocks)
            {
                if (modTypes.TryGetValue(block.ActionType, out Type? modType))
                {
                    var mod = (IModification)Activator.CreateInstance(modType)!;
                    // Clone context so replay doesn't mutate saved log metadata
                    var ctxCopy = new ModificationContext
                    {
                        Folder = block.Context.Folder,
                        FileName = block.Context.FileName,
                        ClassName = block.Context.ClassName,
                        MethodName = block.Context.MethodName,
                        Code = block.Context.Code
                    };
                    mod.Apply(this, ctxCopy);
                }
            }
        }
    }
}
