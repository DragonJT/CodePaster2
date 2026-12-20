using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

public class RoslynRunResult
{
    public bool Success { get; set; }
    public string Output { get; set; } = "";
}

public static class RoslynRunner
{
    public static Task<RoslynRunResult> CompileAndRunAsync(IEnumerable<InMemoryProjectFile> files)
    {
        return Task.Run(() =>
        {
            var fileList = files.ToList();
            if (fileList.Count == 0)
            {
                return new RoslynRunResult { Success = false, Output = "No files in project to run." };
            }

            // 1. Parse all project files into SyntaxTrees
            var syntaxTrees = fileList
                .Select(f => CSharpSyntaxTree.ParseText(f.Code, path: f.FullPath))
                .ToList();

            // 2. Gather metadata references from currently loaded assemblies (.NET Core, System.Numerics, Raylib_cs, etc.)
            var references = AppDomain.CurrentDomain.GetAssemblies()
                .Where(a => !a.IsDynamic && !string.IsNullOrWhiteSpace(a.Location))
                .Select(a => MetadataReference.CreateFromFile(a.Location))
                .Cast<MetadataReference>()
                .ToList();

            // 3. Compile in-memory as a Console Application (supports both Program.Main and top-level statements)
            var compilation = CSharpCompilation.Create(
                assemblyName: $"DynamicProject_{Guid.NewGuid():N}",
                syntaxTrees: syntaxTrees,
                references: references,
                options: new CSharpCompilationOptions(OutputKind.ConsoleApplication)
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

                return new RoslynRunResult
                {
                    Success = false,
                    Output = string.Join("\n", errors)
                };
            }

            // 4. Load compiled assembly in an isolated collectible AssemblyLoadContext and execute EntryPoint
            peStream.Seek(0, SeekOrigin.Begin);
            var loadContext = new AssemblyLoadContext("RunContext", isCollectible: true);
            var originalOut = Console.Out;
            using var outputWriter = new StringWriter();

            try
            {
                Assembly assembly = loadContext.LoadFromStream(peStream);
                MethodInfo? entryPoint = assembly.EntryPoint;

                if (entryPoint == null)
                {
                    return new RoslynRunResult
                    {
                        Success = false,
                        Output = "Compilation succeeded, but no Main() entry point was found."
                    };
                }

                Console.SetOut(outputWriter);

                object?[] parameters = entryPoint.GetParameters().Length == 0
                    ? Array.Empty<object?>()
                    : new object?[] { Array.Empty<string>() };

                entryPoint.Invoke(null, parameters);

                string stdout = outputWriter.ToString();
                return new RoslynRunResult
                {
                    Success = true,
                    Output = string.IsNullOrWhiteSpace(stdout)
                        ? "Program ran and exited cleanly (no console output)."
                        : stdout.TrimEnd()
                };
            }
            catch (TargetInvocationException tie)
            {
                return new RoslynRunResult
                {
                    Success = false,
                    Output = $"[Runtime Exception] {tie.InnerException?.GetType().Name}: {tie.InnerException?.Message}"
                };
            }
            catch (Exception ex)
            {
                return new RoslynRunResult
                {
                    Success = false,
                    Output = $"[Execution Error] {ex.Message}"
                };
            }
            finally
            {
                Console.SetOut(originalOut);
                loadContext.Unload();
            }
        });
    }
}
