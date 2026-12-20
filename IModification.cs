using System.Collections.Generic;

public class ModificationContext
{
    public string Folder { get; set; } = "";
    public string FileName { get; set; } = "";
    public string ClassName { get; set; } = "";
    public string MethodName { get; set; } = "";
    public string Code { get; set; } = "";

    // Maps a source method name in the snippet -> selected target label (e.g., "Update" -> "Player.Update() (Player.cs)")
    public Dictionary<string, string> MethodMappings { get; set; } = new();
}

public class SecondaryTargetSpec
{
    public string Key { get; set; } = "";
    public string CurrentLabel { get; set; } = "";
    public List<string> Options { get; set; } = new();
}

public interface IModification
{
    string DisplayName { get; }
    int Order { get; }
    bool ShowFolderSelector { get; }
    bool ShowPrimaryTarget { get; }
    string TargetPlaceholder { get; }

    List<string> GetTargetOptions(AppState state, string snippetCode);
    bool TryAutoSelectTarget(AppState state, string snippetCode, ModificationContext context, out string displayLabel);
    void OnTargetSelected(AppState state, string selectedOption, ModificationContext context, out string displayLabel);

    // Optional extra dropdowns (used by Replace Methods to show a dropdown per detected method)
    List<SecondaryTargetSpec> GetSecondaryTargets(AppState state, ModificationContext context) => new();
    void OnSecondaryTargetSelected(AppState state, string key, string selectedOption, ModificationContext context) { }

    bool Apply(AppState state, ModificationContext context);
}
