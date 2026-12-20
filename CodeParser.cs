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
    /// Extracts method names from a pasted snippet (handles standalone methods with parameters as well as class-wrapped methods).
    /// </summary>
    public static List<string> GetMethodNamesFromSnippet(string snippetCode)
    {
        return ExtractAllMethodsFromSnippet(snippetCode)
            .Select(m => m.Identifier.Text)
            .Distinct()
            .ToList();
    }

    /// <summary>
    /// Replaces multiple methods in a single file based on a mapping of (SnippetMethodName -> (TargetClassName, TargetMethodName)).
    /// </summary>
    public static string ReplaceMultipleMethodsInFile(
        string existingFileCode,
        string snippetCode,
        IEnumerable<(string SnippetMethodName, string TargetClassName, string TargetMethodName)> replacements)
    {
        if (string.IsNullOrWhiteSpace(existingFileCode) || string.IsNullOrWhiteSpace(snippetCode))
            return existingFileCode;

        existingFileCode = existingFileCode.Replace("\r\n", "\n").Replace("\r", "\n");
        snippetCode = snippetCode.Replace("\r\n", "\n").Replace("\r", "\n");

        var snippetMethods = ExtractAllMethodsFromSnippet(snippetCode);
        if (snippetMethods.Count == 0)
            return existingFileCode;

        var targetTree = CSharpSyntaxTree.ParseText(existingFileCode);
        var targetRoot = targetTree.GetCompilationUnitRoot();

        var nodeMap = new Dictionary<MethodDeclarationSyntax, MethodDeclarationSyntax>();

        foreach (var (snippetMethodName, targetClassName, targetMethodName) in replacements)
        {
            var replacementMethod = snippetMethods.FirstOrDefault(m =>
                m.Identifier.Text.Equals(snippetMethodName, StringComparison.Ordinal));
            if (replacementMethod == null) continue;

            var targetType = targetRoot.DescendantNodes()
                .OfType<TypeDeclarationSyntax>()
                .FirstOrDefault(t => t.Identifier.Text.Equals(targetClassName, StringComparison.Ordinal));
            if (targetType == null) continue;

            var candidateOverloads = targetType.Members
                .OfType<MethodDeclarationSyntax>()
                .Where(m => m.Identifier.Text.Equals(targetMethodName, StringComparison.Ordinal))
                .ToList();

            var oldMethod = candidateOverloads.FirstOrDefault(m =>
                                m.ParameterList.Parameters.Count == replacementMethod.ParameterList.Parameters.Count)
                            ?? candidateOverloads.FirstOrDefault();

            if (oldMethod == null || nodeMap.ContainsKey(oldMethod)) continue;

            // Format indentation cleanly using NormalizeWhitespace and apply oldMethod's indentation & trivia
            string indent = DetectMethodIndentation(oldMethod);
            string normalizedMethodCode = replacementMethod
                .WithoutTrivia()
                .NormalizeWhitespace(indentation: "    ", eol: "\n")
                .ToFullString();

            string indentedCode = IndentBlock(normalizedMethodCode, indent);

            // Wrap in a dummy class so Roslyn ALWAYS parses a MethodDeclarationSyntax cleanly
            var reparsedTree = CSharpSyntaxTree.ParseText($"class __Wrap {{\n{indentedCode}\n}}");
            var reparsedMethod = reparsedTree.GetCompilationUnitRoot()
                .DescendantNodes()
                .OfType<MethodDeclarationSyntax>()
                .FirstOrDefault() ?? replacementMethod;

            var finalMethod = reparsedMethod
                .WithLeadingTrivia(oldMethod.GetLeadingTrivia())
                .WithTrailingTrivia(oldMethod.GetTrailingTrivia());

            nodeMap[oldMethod] = finalMethod;
        }

        if (nodeMap.Count == 0)
            return existingFileCode;

        var updatedRoot = targetRoot.ReplaceNodes(nodeMap.Keys, (oldNode, _) => nodeMap[oldNode]);
        return updatedRoot.ToFullString().Replace("\r\n", "\n").Replace("\r", "\n");
    }

    private static List<MethodDeclarationSyntax> ExtractAllMethodsFromSnippet(string snippetCode)
    {
        if (string.IsNullOrWhiteSpace(snippetCode))
            return new List<MethodDeclarationSyntax>();

        snippetCode = snippetCode.Replace("\r\n", "\n").Replace("\r", "\n");

        // 1. Try parsing directly (works when the snippet already includes a class/struct wrapper)
        var directTree = CSharpSyntaxTree.ParseText(snippetCode);
        var directRoot = directTree.GetCompilationUnitRoot();

        bool hasTypeWrapper = directRoot.DescendantNodes().OfType<TypeDeclarationSyntax>().Any();
        if (hasTypeWrapper)
        {
            return directRoot.DescendantNodes()
                .OfType<MethodDeclarationSyntax>()
                .ToList();
        }

        // 2. Wrap standalone methods inside a dummy class so Roslyn parses methods with modifiers & parameters cleanly
        string wrappedInClass = $"class __DummyContainer {{\n{snippetCode}\n}}";
        var wrappedTree = CSharpSyntaxTree.ParseText(wrappedInClass);
        var wrappedRoot = wrappedTree.GetCompilationUnitRoot();

        var dummyContainer = wrappedRoot.DescendantNodes()
            .OfType<TypeDeclarationSyntax>()
            .FirstOrDefault(t => t.Identifier.Text == "__DummyContainer");

        if (dummyContainer != null)
        {
            return dummyContainer.Members
                .OfType<MethodDeclarationSyntax>()
                .ToList();
        }

        return new List<MethodDeclarationSyntax>();
    }

    /// <summary>
    /// Scans all project files and returns every Class.Method() that contains a control-flow
    /// statement matching the header in snippetCode (e.g., matching if/for/foreach/while/switch).
    /// </summary>
    public static List<ProjectMethodInfo> FindMatchingMethodsForBlock(AppState state, string snippetCode)
    {
        var results = new List<ProjectMethodInfo>();
        if (string.IsNullOrWhiteSpace(snippetCode))
            return results;

        StatementSyntax? sourceStmt = ExtractControlStatementFromSnippet(snippetCode);
        if (sourceStmt == null)
            return results;

        string sourceHeaderKey = GetStatementHeaderKey(sourceStmt);
        if (string.IsNullOrEmpty(sourceHeaderKey))
            return results;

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
                    bool hasMatch = method.DescendantNodes()
                        .OfType<StatementSyntax>()
                        .Any(s => s.Kind() == sourceStmt.Kind() && GetStatementHeaderKey(s) == sourceHeaderKey);

                    if (hasMatch)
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
        }

        return results;
    }

    /// <summary>
    /// Parses a control-flow statement (if, for, foreach, while, switch, try) from snippetCode,
    /// finds the matching statement header in existingFileCode, and replaces its body block.
    /// </summary>
    public static string ReplaceBlockBodyInFile(string existingFileCode, string snippetCode, string? targetMethodName = null)
    {
        if (string.IsNullOrWhiteSpace(existingFileCode) || string.IsNullOrWhiteSpace(snippetCode))
            return existingFileCode;

        existingFileCode = existingFileCode.Replace("\r\n", "\n").Replace("\r", "\n");

        StatementSyntax? sourceStmt = ExtractControlStatementFromSnippet(snippetCode);
        if (sourceStmt == null)
            return existingFileCode;

        string sourceHeaderKey = GetStatementHeaderKey(sourceStmt);
        if (string.IsNullOrEmpty(sourceHeaderKey))
            return existingFileCode;

        var targetTree = CSharpSyntaxTree.ParseText(existingFileCode);
        var targetRoot = targetTree.GetCompilationUnitRoot();

        SyntaxNode searchScope = targetRoot;
        if (!string.IsNullOrWhiteSpace(targetMethodName))
        {
            var methodScope = targetRoot.DescendantNodes()
                .OfType<MethodDeclarationSyntax>()
                .FirstOrDefault(m => m.Identifier.Text.Equals(targetMethodName, StringComparison.Ordinal));
            if (methodScope != null)
                searchScope = methodScope;
        }

        var matchingTargetStmt = searchScope.DescendantNodes()
            .OfType<StatementSyntax>()
            .FirstOrDefault(s => s.Kind() == sourceStmt.Kind() && GetStatementHeaderKey(s) == sourceHeaderKey);

        if (matchingTargetStmt == null)
            return existingFileCode;

        var originalLeadingTrivia = matchingTargetStmt.GetLeadingTrivia();
        var originalTrailingTrivia = matchingTargetStmt.GetTrailingTrivia();

        string indent = DetectStatementIndentation(matchingTargetStmt);
        string formattedNewStmtText = IndentBlock(sourceStmt.WithoutTrivia().ToFullString(), indent).TrimStart(' ', '\t');

        var parsedReplacement = SyntaxFactory.ParseStatement(formattedNewStmtText)
            .WithLeadingTrivia(originalLeadingTrivia)
            .WithTrailingTrivia(originalTrailingTrivia);

        var updatedRoot = targetRoot.ReplaceNode(matchingTargetStmt, parsedReplacement);
        return updatedRoot.ToFullString().Replace("\r\n", "\n").Replace("\r", "\n");
    }

    /// <summary>
    /// Inserts methods/members from a snippet inside the specified target class, struct, or record.
    /// </summary>
    public static string InsertMembersIntoType(string existingFileCode, string targetTypeName, string snippetCode)
    {
        if (string.IsNullOrWhiteSpace(snippetCode))
            return existingFileCode;

        existingFileCode = existingFileCode.Replace("\r\n", "\n").Replace("\r", "\n");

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

        return updatedRoot.ToFullString().Replace("\r\n", "\n").Replace("\r", "\n");
    }

    /// <summary>
    /// Replaces a single existing method inside the target class, struct, or record with the method from the snippet.
    /// </summary>
    public static string ReplaceMethodInType(string existingFileCode, string targetClassName, string targetMethodName, string snippetCode)
    {
        return ReplaceMultipleMethodsInFile(
            existingFileCode,
            snippetCode,
            new[] { (targetMethodName, targetClassName, targetMethodName) }
        );
    }

    /// <summary>
    /// Adds non-duplicate using directives to the top of the file.
    /// </summary>
    public static string AddUsingsToFile(string existingFileCode, string snippetCode)
    {
        if (string.IsNullOrWhiteSpace(snippetCode))
            return existingFileCode;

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

    /// <summary>
    /// Adds non-duplicate [Attribute] declarations onto the specified target type.
    /// </summary>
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

        var existingAttrNames = new HashSet<string>(
            targetType.AttributeLists
                .SelectMany(list => list.Attributes)
                .Select(attr => NormalizeAttributeName(attr.Name.ToString())),
            StringComparer.Ordinal
        );

        string wrappedSnippet = $"{snippetCode}\nclass __Dummy {{ }}";
        var snippetTree = CSharpSyntaxTree.ParseText(wrappedSnippet);
        var snippetRoot = snippetTree.GetCompilationUnitRoot();

        var parsedAttributes = snippetRoot.DescendantNodes()
            .OfType<BaseTypeDeclarationSyntax>()
            .FirstOrDefault()
            ?.AttributeLists
            .SelectMany(list => list.Attributes)
            .ToList() ?? new List<AttributeSyntax>();

        if (parsedAttributes.Count == 0)
        {
            foreach (string rawLine in snippetCode.Split('\n'))
            {
                string cleaned = rawLine.Trim().Trim('[', ']').Trim();
                if (string.IsNullOrWhiteSpace(cleaned)) continue;

                parsedAttributes.Add(SyntaxFactory.Attribute(SyntaxFactory.ParseName(cleaned)));
            }
        }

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

        var originalLeadingTrivia = targetType.GetLeadingTrivia();
        newAttributeLists[0] = newAttributeLists[0].WithLeadingTrivia(originalLeadingTrivia);

        var updatedTargetType = targetType
            .WithLeadingTrivia(SyntaxFactory.Whitespace(indent))
            .AddAttributeLists(newAttributeLists.ToArray());

        var updatedRoot = targetRoot.ReplaceNode(targetType, updatedTargetType);
        return updatedRoot.ToFullString().Replace("\r\n", "\n").Replace("\r", "\n");
    }

    private static StatementSyntax? ExtractControlStatementFromSnippet(string snippetCode)
    {
        snippetCode = snippetCode.Replace("\r\n", "\n").Replace("\r", "\n").Trim();

        string wrappedAsStatements = $"class __DummyClass {{\nvoid __DummyMethod() {{\n{snippetCode}\n}}\n}}";
        var stmtTree = CSharpSyntaxTree.ParseText(wrappedAsStatements);
        var stmtRoot = stmtTree.GetCompilationUnitRoot();

        var foundInDummy = stmtRoot.DescendantNodes()
            .OfType<StatementSyntax>()
            .FirstOrDefault(s => !string.IsNullOrEmpty(GetStatementHeaderKey(s)));

        if (foundInDummy != null)
            return foundInDummy;

        var fullTree = CSharpSyntaxTree.ParseText(snippetCode);
        var fullRoot = fullTree.GetCompilationUnitRoot();

        return fullRoot.DescendantNodes()
            .OfType<StatementSyntax>()
            .FirstOrDefault(s => !string.IsNullOrEmpty(GetStatementHeaderKey(s)));
    }

    private static string GetStatementHeaderKey(StatementSyntax stmt)
    {
        return stmt switch
        {
            IfStatementSyntax ifStmt => $"if({NormalizeCondition(ifStmt.Condition)})",
            WhileStatementSyntax whileStmt => $"while({NormalizeCondition(whileStmt.Condition)})",
            ForStatementSyntax forStmt => $"for({NormalizeTrivia(forStmt.Declaration?.ToString() ?? "")};{NormalizeTrivia(forStmt.Condition?.ToString() ?? "")};{NormalizeTrivia(string.Join(",", forStmt.Incrementors))})",
            ForEachStatementSyntax foreachStmt => $"foreach({NormalizeTrivia(foreachStmt.Type.ToString())} {foreachStmt.Identifier.Text} in {NormalizeTrivia(foreachStmt.Expression.ToString())})",
            SwitchStatementSyntax switchStmt => $"switch({NormalizeCondition(switchStmt.Expression)})",
            TryStatementSyntax => "try",
            _ => ""
        };
    }

    private static string NormalizeCondition(ExpressionSyntax expr)
    {
        while (expr is ParenthesizedExpressionSyntax paren)
        {
            expr = paren.Expression;
        }

        string withoutTrivia = expr.WithoutTrivia().ToFullString();
        return NormalizeTrivia(withoutTrivia);
    }

    private static string NormalizeTrivia(string text)
    {
        return string.Concat(text.Where(c => !char.IsWhiteSpace(c)));
    }

    private static string NormalizeAttributeName(string name)
    {
        string trimmed = name.Trim();
        return trimmed.EndsWith("Attribute", StringComparison.Ordinal)
            ? trimmed[..^"Attribute".Length]
            : trimmed;
    }

    private static List<MemberDeclarationSyntax> ExtractMembersFromSnippet(string snippetCode, string preferredTypeName)
    {
        var snippetTree = CSharpSyntaxTree.ParseText(snippetCode);
        var snippetRoot = snippetTree.GetCompilationUnitRoot();
        var members = new List<MemberDeclarationSyntax>();

        var wrappedClass = snippetRoot.DescendantNodes()
            .OfType<TypeDeclarationSyntax>()
            .FirstOrDefault(t => t.Identifier.Text.Equals(preferredTypeName, StringComparison.Ordinal))
            ?? snippetRoot.DescendantNodes().OfType<TypeDeclarationSyntax>().FirstOrDefault();

        if (wrappedClass != null && wrappedClass.Members.Count > 0)
        {
            members.AddRange(wrappedClass.Members);
            return members;
        }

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

    private static string DetectStatementIndentation(StatementSyntax stmt)
    {
        var leadingWs = stmt.GetLeadingTrivia()
            .LastOrDefault(tr => tr.IsKind(SyntaxKind.WhitespaceTrivia));
        return !string.IsNullOrEmpty(leadingWs.ToString()) ? leadingWs.ToString() : "        ";
    }

    private static string IndentBlock(string code, string indent)
    {
        string trimmed = code.Trim('\r', '\n');
        var lines = trimmed.Split('\n')
            .Select(line => string.IsNullOrWhiteSpace(line) ? "" : indent + line.TrimStart('\r'));
        return string.Join("\n", lines);
    }
}
