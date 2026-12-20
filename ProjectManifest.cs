using System.Text.Json;
using System.Text.Json.Serialization;

public class ProjectFileEntry
{
    public string RelativePath { get; set; } = "";
    public string FileName { get; set; } = "";
    public string Extension { get; set; } = "";
    public DateTime LastModifiedUtc { get; set; }
}

public class ProjectManifest
{
    // Folders to ignore when scanning a C# project directory
    private static readonly HashSet<string> IgnoredFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "bin", "obj", ".git", ".vs", ".idea", "node_modules"
    };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public string ProjectName { get; set; } = "Untitled Project";
    public string RootDirectory { get; set; } = "";
    public DateTime LastScannedUtc { get; set; } = DateTime.UtcNow;

    // Relative folder paths (e.g., "", "UI", "Models/Data")
    public List<string> Folders { get; set; } = new();

    // All tracked files in the project
    public List<ProjectFileEntry> Files { get; set; } = new();

    [JsonIgnore]
    public IEnumerable<string> CSharpFiles => Files
        .Where(f => f.Extension.Equals(".cs", StringComparison.OrdinalIgnoreCase))
        .Select(f => f.RelativePath);

    /// <summary>
    /// Scans the root directory on disk and updates the tracked Folders and Files lists.
    /// </summary>
    public void ScanDirectory(string rootDirectory)
    {
        if (!Directory.Exists(rootDirectory))
            throw new DirectoryNotFoundException($"Project directory not found: {rootDirectory}");

        RootDirectory = Path.GetFullPath(rootDirectory);
        ProjectName = new DirectoryInfo(RootDirectory).Name;
        LastScannedUtc = DateTime.UtcNow;

        Folders.Clear();
        Files.Clear();

        // Include root folder as ""
        Folders.Add("");

        ScanRecursive(RootDirectory);

        Folders.Sort(StringComparer.OrdinalIgnoreCase);
        Files = Files.OrderBy(f => f.RelativePath, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private void ScanRecursive(string currentDir)
    {
        foreach (string subDir in Directory.GetDirectories(currentDir))
        {
            string dirName = Path.GetFileName(subDir);
            if (IgnoredFolders.Contains(dirName)) continue;

            string relFolder = Path.GetRelativePath(RootDirectory, subDir).Replace('\\', '/');
            Folders.Add(relFolder);

            ScanRecursive(subDir);
        }

        foreach (string filePath in Directory.GetFiles(currentDir))
        {
            string relPath = Path.GetRelativePath(RootDirectory, filePath).Replace('\\', '/');
            var info = new FileInfo(filePath);

            Files.Add(new ProjectFileEntry
            {
                RelativePath = relPath,
                FileName = info.Name,
                Extension = info.Extension,
                LastModifiedUtc = info.LastWriteTimeUtc
            });
        }
    }

    /// <summary>
    /// Registers a newly created file into the manifest and saves it.
    /// </summary>
    public void RegisterFile(string relativePath)
    {
        string normalized = relativePath.Replace('\\', '/').TrimStart('/');
        string fullPath = Path.Combine(RootDirectory, normalized);

        string? folder = Path.GetDirectoryName(normalized)?.Replace('\\', '/');
        if (!string.IsNullOrEmpty(folder) && !Folders.Contains(folder))
        {
            Folders.Add(folder);
            Folders.Sort(StringComparer.OrdinalIgnoreCase);
        }

        Files.RemoveAll(f => f.RelativePath.Equals(normalized, StringComparison.OrdinalIgnoreCase));
        Files.Add(new ProjectFileEntry
        {
            RelativePath = normalized,
            FileName = Path.GetFileName(normalized),
            Extension = Path.GetExtension(normalized),
            LastModifiedUtc = File.Exists(fullPath) ? File.GetLastWriteTimeUtc(fullPath) : DateTime.UtcNow
        });

        Files = Files.OrderBy(f => f.RelativePath, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    /// Saves the project manifest to a JSON file.
    /// </summary>
    public void Save(string manifestFilePath)
    {
        string json = JsonSerializer.Serialize(this, JsonOptions);
        File.WriteAllText(manifestFilePath, json);
    }

    /// <summary>
    /// Loads a project manifest from a JSON file.
    /// </summary>
    public static ProjectManifest Load(string manifestFilePath)
    {
        if (!File.Exists(manifestFilePath))
            return new ProjectManifest();

        string json = File.ReadAllText(manifestFilePath);
        return JsonSerializer.Deserialize<ProjectManifest>(json, JsonOptions) ?? new ProjectManifest();
    }

    public string ManifestFilePath => string.IsNullOrEmpty(RootDirectory)
        ? "project.aistudio.json"
        : Path.Combine(RootDirectory, "project.aistudio.json");

    /// <summary>
    /// Writes a new C# file into the project directory, registers it in the manifest, and saves the manifest.
    /// </summary>
    public string CreateNewFile(string folder, string fileName, string code)
    {
        if (string.IsNullOrWhiteSpace(RootDirectory) || !Directory.Exists(RootDirectory))
            throw new InvalidOperationException("Project root directory is not set or does not exist.");

        if (string.IsNullOrWhiteSpace(fileName))
            throw new ArgumentException("Filename cannot be empty.", nameof(fileName));

        string relativePath = string.IsNullOrWhiteSpace(folder)
            ? fileName
            : $"{folder.Trim('/')}/{fileName}";

        string fullPath = Path.Combine(RootDirectory, relativePath.Replace('/', Path.DirectorySeparatorChar));
        string? targetDir = Path.GetDirectoryName(fullPath);

        if (!string.IsNullOrEmpty(targetDir))
            Directory.CreateDirectory(targetDir);

        File.WriteAllText(fullPath, code);
        RegisterFile(relativePath);
        Save(ManifestFilePath);

        return relativePath;
    }

}
