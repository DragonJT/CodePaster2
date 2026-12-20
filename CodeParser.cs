using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public class ProjectMethodInfo
{
    public string MethodName { get; set; } = "";
    public string ClassName { get; set; } = "";
    public InMemoryProjectFile File { get; set; } = null!;
    public string DisplayLabel => $"{ClassName}.{MethodName}() ({File.FullPath})";
}

public static class CodeParser
{
    /// <summary>
    /// Returns ".cs" filenames for all top-level types (class, struct, interface, enum, record) in the given code.
    /// </summary>
    public static List<string> GetFileNamesFromTypes(string code)
    {
        return GetTypeNames(code)
            .Select(name => $"{name}.cs")
            .ToList();
    }

    /// <summary>
    /// Returns all top-level type identifiers (class, struct, interface, enum, record) in the given code.
    /// </summary>
    public static List<string> GetTypeNames(string code)
    {
        if (string.IsNullOrWhiteSpace(code))
            return new List<string>();

        var tree = CSharpSyntaxTree.ParseText(code);
        var root = tree.GetCompilationUnitRoot();

        return root.DescendantNodes()
            .OfType<BaseTypeDeclarationSyntax>()
            .Where(t => t.Parent is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax)
            .Select(t => t.Identifier.Text)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct()
            .ToList();
    }

    /// <summary>
    /// Scans all in-memory project files and returns every declared method along with its owning class and file.
    /// </summary>
    public static List<ProjectMethodInfo> GetAllProjectMethods(AppState state)
    {
        var results = new List<ProjectMethodInfo>();

        foreach (var file in state.ProjectFiles)
        {
            if (string.IsNullOrWhiteSpace(file.Code)) continue;

            var tree = CSharpSyntaxTree.ParseText(file.Code);
            var root = tree.GetCompilationUnitRoot();

            foreach (var typeDecl in root.DescendantNodes().OfType<TypeDeclarationSyntax>())
            {
                string className = typeDecl.Identifier.Text;
                foreach (var method in typeDecl.Members.OfType<MethodDeclarationSyntax>())
                {
                    results.Add(new ProjectMethodInfo
                    {
                        MethodName = method.Identifier.Text,
                        ClassName = className,
                        File = file
                    });
                }
            }
        }

        return results;
    }

    /// <summary>
    /// Extracts method names from a pasted snippet (supports both standalone methods and methods wrapped in a class).
    /// </summary>
    public static List<string> GetMethodNamesFromSnippet(string snippetCode)
    {
        if (string.IsNullOrWhiteSpace(snippetCode))
            return new List<string>();

        var tree = CSharpSyntaxTree.ParseText(snippetCode);
        var root = tree.GetCompilationUnitRoot();

        var names = root.DescendantNodes()
            .OfType<MethodDeclarationSyntax>()
            .Select(m => m.Identifier.Text)
            .ToList();

        // Roslyn parses standalone methods with access modifiers or bodies at root level as GlobalStatementSyntax
        if (names.Count == 0)
        {
            foreach (var global in root.Members.OfType<GlobalStatementSyntax>())
            {
                if (SyntaxFactory.ParseMemberDeclaration(global.ToFullString()) is MethodDeclarationSyntax parsedMethod)
                {
                    names.Add(parsedMethod.Identifier.Text);
                }
            }
        }

        return names.Distinct().ToList();
    }

    /// <summary>
    /// Inserts methods/members from a snippet inside the specified target class, struct, or record.
    /// </summary>
    public static string InsertMembersIntoType(string existingFileCode, string targetTypeName, string snippetCode)
    {
        if (string.IsNullOrWhiteSpace(snippetCode))
            return existingFileCode;

        var targetTree = CSharpSyntaxTree.ParseText(existingFileCode);
        var targetRoot = targetTree.GetCompilationUnitRoot();

        var targetType = targetRoot.DescendantNodes()
            .OfType<TypeDeclarationSyntax>()
            .FirstOrDefault(t => t.Identifier.Text.Equals(targetTypeName, StringComparison.Ordinal));

        if (targetType == null)
            return existingFileCode + "\n\n" + snippetCode;

        var membersToInsert = ExtractMembersFromSnippet(snippetCode, targetTypeName);
        if (membersToInsert.Count == 0)
            return existingFileCode;

        string indent = DetectMemberIndentation(targetType);

        var formattedMembers = membersToInsert.Select(m =>
        {
            string formattedText = "\n\n" + IndentBlock(m.ToFullString(), indent) + "\n";
            return SyntaxFactory.ParseMemberDeclaration(formattedText) ?? m;
        }).ToArray();

        var updatedType = targetType.AddMembers(formattedMembers);
        var updatedRoot = targetRoot.ReplaceNode(targetType, updatedType);

        return updatedRoot.ToFullString();
    }

    /// <summary>
    /// Replaces an existing method inside the target class, struct, or record with the method from the snippet.
    /// </summary>
    public static string ReplaceMethodInType(string existingFileCode, string targetClassName, string targetMethodName, string snippetCode)
    {
        if (string.IsNullOrWhiteSpace(snippetCode))
            return existingFileCode;

        var targetTree = CSharpSyntaxTree.ParseText(existingFileCode);
        var targetRoot = targetTree.GetCompilationUnitRoot();

        var targetType = targetRoot.DescendantNodes()
            .OfType<TypeDeclarationSyntax>()
            .FirstOrDefault(t => t.Identifier.Text.Equals(targetClassName, StringComparison.Ordinal));

        if (targetType == null)
            return existingFileCode;

        var oldMethod = targetType.Members
            .OfType<MethodDeclarationSyntax>()
            .FirstOrDefault(m => m.Identifier.Text.Equals(targetMethodName, StringComparison.Ordinal));

        if (oldMethod == null)
            return existingFileCode;

        var replacementMethod = ExtractMethodFromSnippet(snippetCode, targetMethodName);
        if (replacementMethod == null)
            return existingFileCode;

        string indent = DetectMethodIndentation(oldMethod);
        string formattedText = IndentBlock(replacementMethod.ToFullString(), indent);

        var formattedMethod = (SyntaxFactory.ParseMemberDeclaration(formattedText) as MethodDeclarationSyntax ?? replacementMethod)
            .WithLeadingTrivia(oldMethod.GetLeadingTrivia())
            .WithTrailingTrivia(oldMethod.GetTrailingTrivia());

        var updatedRoot = targetRoot.ReplaceNode(oldMethod, formattedMethod);
        return updatedRoot.ToFullString();
    }

    private static List<MemberDeclarationSyntax> ExtractMembersFromSnippet(string snippetCode, string preferredTypeName)
    {
        var snippetTree = CSharpSyntaxTree.ParseText(snippetCode);
        var snippetRoot = snippetTree.GetCompilationUnitRoot();
        var members = new List<MemberDeclarationSyntax>();

        // If the snippet wrapped the members inside a class declaration, extract its inner members
        var wrappedClass = snippetRoot.DescendantNodes()
            .OfType<TypeDeclarationSyntax>()
            .FirstOrDefault(t => t.Identifier.Text.Equals(preferredTypeName, StringComparison.Ordinal))
            ?? snippetRoot.DescendantNodes().OfType<TypeDeclarationSyntax>().FirstOrDefault();

        if (wrappedClass != null && wrappedClass.Members.Count > 0)
        {
            members.AddRange(wrappedClass.Members);
            return members;
        }

        // Otherwise extract raw top-level members/methods
        foreach (var member in snippetRoot.Members)
        {
            if (member is GlobalStatementSyntax)
            {
                var parsedMember = SyntaxFactory.ParseMemberDeclaration(member.ToFullString());
                if (parsedMember != null)
                    members.Add(parsedMember);
            }
            else
            {
                members.Add(member);
            }
        }

        return members;
    }

    private static MethodDeclarationSyntax? ExtractMethodFromSnippet(string snippetCode, string preferredMethodName)
    {
        var snippetTree = CSharpSyntaxTree.ParseText(snippetCode);
        var snippetRoot = snippetTree.GetCompilationUnitRoot();

        var method = snippetRoot.DescendantNodes()
            .OfType<MethodDeclarationSyntax>()
            .FirstOrDefault(m => m.Identifier.Text.Equals(preferredMethodName, StringComparison.Ordinal))
            ?? snippetRoot.DescendantNodes().OfType<MethodDeclarationSyntax>().FirstOrDefault();

        if (method != null)
            return method;

        foreach (var global in snippetRoot.Members.OfType<GlobalStatementSyntax>())
        {
            if (SyntaxFactory.ParseMemberDeclaration(global.ToFullString()) is MethodDeclarationSyntax parsed)
                return parsed;
        }

        return null;
    }

    private static string DetectMemberIndentation(TypeDeclarationSyntax typeDecl)
    {
        var firstMember = typeDecl.Members.FirstOrDefault();
        if (firstMember != null)
        {
            var leadingWs = firstMember.GetLeadingTrivia()
                .LastOrDefault(tr => tr.IsKind(SyntaxKind.WhitespaceTrivia));
            if (!string.IsNullOrEmpty(leadingWs.ToString()))
                return leadingWs.ToString();
        }
        return "    ";
    }

    private static string DetectMethodIndentation(MethodDeclarationSyntax method)
    {
        var leadingWs = method.GetLeadingTrivia()
            .LastOrDefault(tr => tr.IsKind(SyntaxKind.WhitespaceTrivia));
        return !string.IsNullOrEmpty(leadingWs.ToString()) ? leadingWs.ToString() : "    ";
    }

    private static string IndentBlock(string code, string indent)
    {
        string trimmed = code.Trim('\r', '\n');
        var lines = trimmed.Split('\n')
            .Select(line => string.IsNullOrWhiteSpace(line) ? "" : indent + line.TrimStart('\r'));
        return string.Join("\n", lines);
    }

    public static string AddUsingsToFile(string existingFileCode, string snippetCode)
    {
        if (string.IsNullOrWhiteSpace(snippetCode))
            return existingFileCode;

        // Normalize existing line endings to \n so Raylib never sees stray \r characters
        existingFileCode = existingFileCode.Replace("\r\n", "\n").Replace("\r", "\n");

        var targetTree = CSharpSyntaxTree.ParseText(existingFileCode);
        var targetRoot = targetTree.GetCompilationUnitRoot();

        var existingUsings = new HashSet<string>(
            targetRoot.Usings
                .Where(u => u.Name != null)
                .Select(u => u.Name!.ToString()),
            StringComparer.Ordinal
        );

        var snippetTree = CSharpSyntaxTree.ParseText(snippetCode);
        var snippetRoot = snippetTree.GetCompilationUnitRoot();

        var newDirectives = new List<UsingDirectiveSyntax>();

        foreach (var u in snippetRoot.Usings)
        {
            if (u.Name == null) continue;
            string ns = u.Name.ToString();
            if (existingUsings.Add(ns))
            {
                newDirectives.Add(
                    SyntaxFactory.UsingDirective(SyntaxFactory.ParseName($" {ns}"))
                        .WithTrailingTrivia(SyntaxFactory.LineFeed)
                );
            }
        }

        // Fallback: if bare namespace lines like "System.IO" were pasted without "using"
        if (newDirectives.Count == 0)
        {
            foreach (string rawLine in snippetCode.Split('\n'))
            {
                string cleaned = rawLine.Trim().TrimEnd(';');
                if (cleaned.StartsWith("using ")) cleaned = cleaned[6..].Trim();
                if (string.IsNullOrWhiteSpace(cleaned) || cleaned.Contains(' ')) continue;

                if (existingUsings.Add(cleaned))
                {
                    newDirectives.Add(
                        SyntaxFactory.UsingDirective(SyntaxFactory.ParseName($" {cleaned}"))
                            .WithTrailingTrivia(SyntaxFactory.LineFeed)
                    );
                }
            }
        }

        if (newDirectives.Count == 0)
            return existingFileCode;

        // Add a blank line before the first class/namespace if the file had no usings previously
        if (targetRoot.Usings.Count == 0 && targetRoot.Members.Count > 0)
        {
            newDirectives[^1] = newDirectives[^1].WithTrailingTrivia(
                SyntaxFactory.LineFeed,
                SyntaxFactory.LineFeed
            );
        }

        var updatedRoot = targetRoot.AddUsings(newDirectives.ToArray());
        return updatedRoot.ToFullString().Replace("\r\n", "\n").Replace("\r", "\n");
    }

    public static string AddAttributesToType(string existingFileCode, string targetTypeName, string snippetCode)
    {
        if (string.IsNullOrWhiteSpace(snippetCode))
            return existingFileCode;

        existingFileCode = existingFileCode.Replace("\r\n", "\n").Replace("\r", "\n");

        var targetTree = CSharpSyntaxTree.ParseText(existingFileCode);
        var targetRoot = targetTree.GetCompilationUnitRoot();

        var targetType = targetRoot.DescendantNodes()
            .OfType<BaseTypeDeclarationSyntax>()
            .FirstOrDefault(t => t.Identifier.Text.Equals(targetTypeName, StringComparison.Ordinal));

        if (targetType == null)
            return existingFileCode;

        // Collect existing attribute names on the target class to prevent duplicates
        var existingAttrNames = new HashSet<string>(
            targetType.AttributeLists
                .SelectMany(list => list.Attributes)
                .Select(attr => NormalizeAttributeName(attr.Name.ToString())),
            StringComparer.Ordinal
        );

        // Parse attribute lists from the snippet (wraps in a dummy class so Roslyn parses [Attr] cleanly)
        string wrappedSnippet = $"{snippetCode}\nclass __Dummy {{ }}";
        var snippetTree = CSharpSyntaxTree.ParseText(wrappedSnippet);
        var snippetRoot = snippetTree.GetCompilationUnitRoot();

        var parsedAttributes = snippetRoot.DescendantNodes()
            .OfType<BaseTypeDeclarationSyntax>()
            .FirstOrDefault()
            ?.AttributeLists
            .SelectMany(list => list.Attributes)
            .ToList() ?? new List<AttributeSyntax>();

        // Fallback: if user typed bare identifier(s) without brackets like "Main"
        if (parsedAttributes.Count == 0)
        {
            foreach (string rawLine in snippetCode.Split('\n'))
            {
                string cleaned = rawLine.Trim().Trim('[', ']').Trim();
                if (string.IsNullOrWhiteSpace(cleaned)) continue;

                var fallbackAttr = SyntaxFactory.Attribute(SyntaxFactory.ParseName(cleaned));
                parsedAttributes.Add(fallbackAttr);
            }
        }

        // Detect indentation of the target class declaration
        string indent = "";
        var leadingWs = targetType.GetLeadingTrivia().LastOrDefault(tr => tr.IsKind(SyntaxKind.WhitespaceTrivia));
        if (!string.IsNullOrEmpty(leadingWs.ToString()))
            indent = leadingWs.ToString();

        var newAttributeLists = new List<AttributeListSyntax>();

        foreach (var attr in parsedAttributes)
        {
            string normalizedName = NormalizeAttributeName(attr.Name.ToString());
            if (!existingAttrNames.Add(normalizedName)) continue;

            var attrList = SyntaxFactory.AttributeList(SyntaxFactory.SingletonSeparatedList(attr))
                .WithLeadingTrivia(SyntaxFactory.Whitespace(indent))
                .WithTrailingTrivia(SyntaxFactory.LineFeed);

            newAttributeLists.Add(attrList);
        }

        if (newAttributeLists.Count == 0)
            return existingFileCode;

        // Move any leading comments/blank lines above the class onto the first new attribute list
        var originalLeadingTrivia = targetType.GetLeadingTrivia();
        newAttributeLists[0] = newAttributeLists[0].WithLeadingTrivia(originalLeadingTrivia);

        // Ensure the class declaration itself starts cleanly with its indentation on the line after the attribute
        var updatedTargetType = targetType
            .WithLeadingTrivia(SyntaxFactory.Whitespace(indent))
            .AddAttributeLists(newAttributeLists.ToArray());

        var updatedRoot = targetRoot.ReplaceNode(targetType, updatedTargetType);
        return updatedRoot.ToFullString().Replace("\r\n", "\n").Replace("\r", "\n");
    }

    private static string NormalizeAttributeName(string name)
    {
        string trimmed = name.Trim();
        return trimmed.EndsWith("Attribute", StringComparison.Ordinal)
            ? trimmed[..^"Attribute".Length]
            : trimmed;
    }

}
