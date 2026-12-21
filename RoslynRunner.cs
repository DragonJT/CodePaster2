using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

public class CompiledGameSession : IDisposable
{
    private readonly AssemblyLoadContext _loadContext;
    private readonly object _instance;
    private readonly MethodInfo? _initMethod;
    private readonly MethodInfo? _updateMethod;
    private readonly MethodInfo? _drawMethod;
    private readonly bool _updateTakesDeltaTime;

    private readonly PropertyInfo? _screenWidthProp;
    private readonly PropertyInfo? _screenHeightProp;
    private readonly PropertyInfo? _screenMousePosProp;
    private readonly PropertyInfo? _screenMouseXProp;
    private readonly PropertyInfo? _screenMouseYProp;
    private readonly PropertyInfo? _screenShouldCloseProp;

    private readonly StringBuilder _consoleBuffer = new();

    public string ClassName { get; }
    public bool HasLoopMethods => _updateMethod != null || _drawMethod != null;
    public string ConsoleOutput => _consoleBuffer.ToString();

    public bool IsExitRequested =>
        _screenShouldCloseProp?.GetValue(null) is bool shouldClose && shouldClose;

    public CompiledGameSession(
        AssemblyLoadContext loadContext,
        object instance,
        MethodInfo? initMethod,
        MethodInfo? updateMethod,
        MethodInfo? drawMethod,
        Type? screenType)
    {
        _loadContext = loadContext;
        _instance = instance;
        _initMethod = initMethod;
        _updateMethod = updateMethod;
        _drawMethod = drawMethod;
        _updateTakesDeltaTime = _updateMethod?.GetParameters().Length == 1;
        ClassName = instance.GetType().Name;

        _screenWidthProp = screenType?.GetProperty("Width", BindingFlags.Public | BindingFlags.Static);
        _screenHeightProp = screenType?.GetProperty("Height", BindingFlags.Public | BindingFlags.Static);
        _screenMousePosProp = screenType?.GetProperty("MousePosition", BindingFlags.Public | BindingFlags.Static);
        _screenMouseXProp = screenType?.GetProperty("MouseX", BindingFlags.Public | BindingFlags.Static);
        _screenMouseYProp = screenType?.GetProperty("MouseY", BindingFlags.Public | BindingFlags.Static);
        _screenShouldCloseProp = screenType?.GetProperty("ShouldClose", BindingFlags.Public | BindingFlags.Static);
    }

    public void SetViewportSize(int width, int height)
    {
        _screenWidthProp?.SetValue(null, width);
        _screenHeightProp?.SetValue(null, height);
    }

    public void SetMousePosition(System.Numerics.Vector2 localMousePos)
    {
        _screenMousePosProp?.SetValue(null, localMousePos);
        _screenMouseXProp?.SetValue(null, localMousePos.X);
        _screenMouseYProp?.SetValue(null, localMousePos.Y);
    }

    public void InvokeInit()
    {
        if (_initMethod == null) return;
        RunWithConsoleCapture(() => _initMethod.Invoke(_instance, null));
    }

    public void InvokeUpdate(float dt)
    {
        if (_updateMethod == null) return;
        object?[] args = _updateTakesDeltaTime ? new object?[] { dt } : Array.Empty<object?>();
        RunWithConsoleCapture(() => _updateMethod.Invoke(_instance, args));
    }

    public void InvokeDraw()
    {
        if (_drawMethod == null) return;
        RunWithConsoleCapture(() => _drawMethod.Invoke(_instance, null));
    }

    private void RunWithConsoleCapture(Action action)
    {
        var originalOut = Console.Out;
        using var writer = new StringWriter();
        try
        {
            Console.SetOut(writer);
            action();
        }
        finally
        {
            Console.SetOut(originalOut);
            string text = writer.ToString();
            if (!string.IsNullOrEmpty(text))
            {
                _consoleBuffer.Append(text.Replace("\r\n", "\n").Replace("\r", "\n"));
            }
        }
    }

    public void Dispose()
    {
        _loadContext.Unload();
    }
}

public class RoslynCompileResult
{
    public bool Success { get; set; }
    public string Message { get; set; } = "";
    public CompiledGameSession? Session { get; set; }
}

public static class RoslynRunner
{
    public static RoslynCompileResult CompileGame(IEnumerable<InMemoryProjectFile> files)
    {
        var fileList = files.ToList();
        if (fileList.Count == 0)
        {
            return new RoslynCompileResult { Success = false, Message = "No files in project to run." };
        }

        // 1. Parse all project files + inject [Main] attribute and Screen helper
        var syntaxTrees = fileList
            .Select(f => CSharpSyntaxTree.ParseText(f.Code, path: f.FullPath))
            .ToList();

        syntaxTrees.Add(CSharpSyntaxTree.ParseText(
            """
            using System;
            using System.Numerics;

            [AttributeUsage(AttributeTargets.Class)]
            public sealed class MainAttribute : Attribute { }

            public static class Screen
            {
                public static int Width { get; internal set; }
                public static int Height { get; internal set; }
                public static Vector2 MousePosition { get; internal set; }
                public static float MouseX { get; internal set; }
                public static float MouseY { get; internal set; }
                public static bool ShouldClose { get; private set; }

                public static void Exit() => ShouldClose = true;
            }
            """,
            path: "__EmbeddedHostGlobals.g.cs"
        ));

        // 2. Gather metadata references (explicitly ensure System.Console and core .NET assemblies are loaded)
        _ = typeof(Console).Assembly;

        var references = new List<MetadataReference>();
        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") is string tpa)
        {
            foreach (string path in tpa.Split(Path.PathSeparator))
            {
                if (!string.IsNullOrWhiteSpace(path) && File.Exists(path) && seenPaths.Add(path))
                {
                    references.Add(MetadataReference.CreateFromFile(path));
                }
            }
        }

        foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (!asm.IsDynamic && !string.IsNullOrWhiteSpace(asm.Location) && seenPaths.Add(asm.Location))
            {
                references.Add(MetadataReference.CreateFromFile(asm.Location));
            }
        }

        // 3. Compile as a DLL
        var compilation = CSharpCompilation.Create(
            assemblyName: $"DynamicGame_{Guid.NewGuid():N}",
            syntaxTrees: syntaxTrees,
            references: references,
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
        );

        using var peStream = new MemoryStream();
        var emitResult = compilation.Emit(peStream);

        if (!emitResult.Success)
        {
            var errors = emitResult.Diagnostics
                .Where(d => d.Severity == DiagnosticSeverity.Error)
                .Select(d =>
                {
                    var lineSpan = d.Location.GetLineSpan();
                    string file = Path.GetFileName(lineSpan.Path);
                    int line = lineSpan.StartLinePosition.Line + 1;
                    return $"[Error] {file} (Line {line}): {d.GetMessage()}";
                });

            return new RoslynCompileResult
            {
                Success = false,
                Message = string.Join("\n", errors)
            };
        }

        // 4. Load assembly, locate [Main] class (or fallback to any class with Init/Update/Draw)
        peStream.Seek(0, SeekOrigin.Begin);
        var loadContext = new AssemblyLoadContext("GameRunContext", isCollectible: true);

        try
        {
            Assembly assembly = loadContext.LoadFromStream(peStream);
            Type? screenType = assembly.GetType("Screen");

            Type? gameType = assembly.GetTypes()
                .FirstOrDefault(t =>
                    t.IsClass &&
                    !t.IsAbstract &&
                    t.GetCustomAttributes(inherit: false)
                     .Any(attr => attr.GetType().Name is "MainAttribute" or "Main"))
                ?? assembly.GetTypes().FirstOrDefault(t =>
                    t.IsClass &&
                    !t.IsAbstract &&
                    t.GetConstructor(Type.EmptyTypes) != null &&
                    (t.GetMethod("Init", Type.EmptyTypes) != null ||
                     t.GetMethod("Draw", Type.EmptyTypes) != null ||
                     t.GetMethod("Update", Type.EmptyTypes) != null ||
                     t.GetMethod("Update", new[] { typeof(float) }) != null));

            if (gameType == null)
            {
                loadContext.Unload();
                return new RoslynCompileResult
                {
                    Success = false,
                    Message = "No [Main] class (or class with Init/Update/Draw) was found."
                };
            }

            object instance = Activator.CreateInstance(gameType)!;
            MethodInfo? initMethod = gameType.GetMethod("Init", Type.EmptyTypes);
            MethodInfo? updateMethod = gameType.GetMethod("Update", new[] { typeof(float) })
                                    ?? gameType.GetMethod("Update", Type.EmptyTypes);
            MethodInfo? drawMethod = gameType.GetMethod("Draw", Type.EmptyTypes);

            var session = new CompiledGameSession(loadContext, instance, initMethod, updateMethod, drawMethod, screenType);
            return new RoslynCompileResult
            {
                Success = true,
                Message = $"Running {gameType.Name}...",
                Session = session
            };
        }
        catch (Exception ex)
        {
            loadContext.Unload();
            return new RoslynCompileResult
            {
                Success = false,
                Message = $"[Load Error] {ex.Message}"
            };
        }
    }
}
