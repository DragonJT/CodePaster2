using System.Collections.Generic;

public class ModificationContext
{
    public string Folder { get; set; } = "";
    public string FileName { get; set; } = "";
    public string ClassName { get; set; } = "";
    public string MethodName { get; set; } = "";
    public string Code { get; set; } = "";
}

public interface IModification
{
    string DisplayName { get; }
    int Order { get; }
    bool ShowFolderSelector { get; }
    string TargetPlaceholder { get; }

    /// <summary>
    /// Populates the target dropdown options based on the current code snippet and project state.
    /// </summary>
    List<string> GetTargetOptions(AppState state, string snippetCode);

    /// <summary>
    /// Optional auto-selection when no target is chosen yet (returns true if a target was matched).
    /// </summary>
    bool TryAutoSelectTarget(AppState state, string snippetCode, ModificationContext context, out string displayLabel);

    /// <summary>
    /// Updates context fields when the user picks an option from the target dropdown.
    /// </summary>
    void OnTargetSelected(AppState state, string selectedOption, ModificationContext context, out string displayLabel);

    /// <summary>
    /// Executes the modification against AppState. Returns true if applied successfully.
    /// </summary>
    bool Apply(AppState state, ModificationContext context);
}
