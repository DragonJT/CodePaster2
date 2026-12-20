using System;
using System.Collections.Generic;
using Raylib_cs;

public class CodeEditor : TextEditor
{
    public Color KeywordColor { get; set; } = new Color(86, 156, 214, 255);   // Blue
    public Color TypeColor { get; set; } = new Color(78, 201, 176, 255);      // Teal
    public Color StringColor { get; set; } = new Color(206, 145, 120, 255);   // Peach/Orange
    public Color CommentColor { get; set; } = new Color(106, 153, 85, 255);   // Green
    public Color NumberColor { get; set; } = new Color(181, 206, 168, 255);   // Soft Green

    private static readonly HashSet<string> Keywords = new()
    {
        "using", "namespace", "class", "struct", "enum", "interface",
        "public", "private", "protected", "internal", "static", "readonly", "const",
        "void", "new", "return", "if", "else", "for", "foreach", "while", "do",
        "switch", "case", "break", "continue", "true", "false", "null", "var"
    };

    private static readonly HashSet<string> Types = new()
    {
        "int", "float", "double", "bool", "string", "char", "byte", "long",
        "Vector2", "Vector3", "Color", "Rectangle", "Raylib", "KeyboardKey", "MouseButton"
    };

    public CodeEditor(Rectangle bounds) : base(bounds)
    {
    }

    protected override void DrawLineText(string line, int lineIndex, float x, float y)
    {
        float currentX = x;
        int i = 0;

        while (i < line.Length)
        {
            // Single-line comment
            if (i + 1 < line.Length && line[i] == '/' && line[i + 1] == '/')
            {
                string comment = line.Substring(i);
                Raylib.DrawText(comment, (int)currentX, (int)y, Theme.FontSize, CommentColor);
                break;
            }

            // String literal
            if (line[i] == '"')
            {
                int start = i++;
                while (i < line.Length)
                {
                    if (line[i] == '\\' && i + 1 < line.Length) { i += 2; continue; }
                    if (line[i] == '"') { i++; break; }
                    i++;
                }
                string strToken = line.Substring(start, i - start);
                currentX += DrawToken(strToken, currentX, y, StringColor);
                continue;
            }

            // Numbers
            if (char.IsDigit(line[i]) && (i == 0 || !char.IsLetterOrDigit(line[i - 1])))
            {
                int start = i;
                while (i < line.Length && (char.IsDigit(line[i]) || line[i] == '.' || line[i] == 'f'))
                    i++;

                string numToken = line.Substring(start, i - start);
                currentX += DrawToken(numToken, currentX, y, NumberColor);
                continue;
            }

            // Identifiers / Keywords / Types
            if (char.IsLetter(line[i]) || line[i] == '_')
            {
                int start = i;
                while (i < line.Length && (char.IsLetterOrDigit(line[i]) || line[i] == '_'))
                    i++;

                string word = line.Substring(start, i - start);
                Color color = TextColor;

                if (Keywords.Contains(word)) color = KeywordColor;
                else if (Types.Contains(word)) color = TypeColor;

                currentX += DrawToken(word, currentX, y, color);
                continue;
            }

            // Whitespace & Punctuation
            int pStart = i;
            while (i < line.Length &&
                   !char.IsLetterOrDigit(line[i]) &&
                   line[i] != '_' &&
                   line[i] != '"' &&
                   !(i + 1 < line.Length && line[i] == '/' && line[i + 1] == '/'))
            {
                i++;
            }

            string punct = line.Substring(pStart, i - pStart);
            currentX += DrawToken(punct, currentX, y, TextColor);
        }
    }

    private float DrawToken(string token, float x, float y, Color color)
    {
        Raylib.DrawText(token, (int)x, (int)y, Theme.FontSize, color);
        return Raylib.MeasureText(token, Theme.FontSize) + Math.Max(1, Theme.FontSize / 10);
    }
}
