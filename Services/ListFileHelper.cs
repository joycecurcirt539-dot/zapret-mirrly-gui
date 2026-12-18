using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace ZapretMirrlyGUI.Services;

/// <summary>
/// Normalizes domain/ipset list files to UTF-8 without BOM and CRLF line endings
/// so winws2.exe (C/Cygwin fgets) parses every entry reliably.
/// </summary>
public static class ListFileHelper
{
    public static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    public static bool IsUserListFileName(string? fileName)
    {
        return !string.IsNullOrEmpty(fileName) &&
               fileName.EndsWith("-user.txt", StringComparison.OrdinalIgnoreCase);
    }

    public static string NormalizeLineEndingsToLf(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return "";

        string clean = text[0] == '\uFEFF' ? text.Substring(1) : text;
        clean = clean.Replace("\r\n", "\n");
        if (clean.IndexOf('\r') >= 0)
            clean = clean.Replace('\r', '\n');
        return clean;
    }

    public static string FormatForDisk(string? text)
    {
        string lf = NormalizeLineEndingsToLf(text);
        if (lf.Length == 0)
            return "";

        string crlf = lf.Replace("\n", "\r\n");
        if (!crlf.EndsWith("\r\n", StringComparison.Ordinal))
            crlf += "\r\n";
        return crlf;
    }

    public static string ReadNormalizedText(string filePath)
    {
        string raw = File.ReadAllText(filePath, Encoding.UTF8);
        return NormalizeLineEndingsToLf(raw);
    }

    public static void WriteNormalizedText(string filePath, string? content)
    {
        string? parent = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(parent))
            Directory.CreateDirectory(parent);

        string formatted = FormatForDisk(content);
        File.WriteAllText(filePath, formatted, Utf8NoBom);
    }

    public static bool AreContentsEquivalent(string? a, string? b)
    {
        string normA = NormalizeLineEndingsToLf(a).TrimEnd('\n');
        string normB = NormalizeLineEndingsToLf(b).TrimEnd('\n');
        return string.Equals(normA, normB, StringComparison.Ordinal);
    }

    public static bool RepairFileIfCorrupted(string filePath)
    {
        if (!File.Exists(filePath))
            return false;

        try
        {
            var attrs = File.GetAttributes(filePath);
            if ((attrs & FileAttributes.ReparsePoint) != 0)
                return false;

            bool hasBom = false;
            bool hasLoneCr = false;
            byte lastByte = 0;
            long totalRead = 0;

            using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 65536))
            {
                if (fs.Length == 0)
                    return false;

                byte[] buffer = new byte[65536];
                byte[] header = new byte[3];
                int headerFilled = 0;
                bool prevWasCr = false;

                int bytesRead;
                while ((bytesRead = fs.Read(buffer, 0, buffer.Length)) > 0)
                {
                    int startIdx = 0;
                    if (headerFilled < 3)
                    {
                        int take = Math.Min(3 - headerFilled, bytesRead);
                        Array.Copy(buffer, 0, header, headerFilled, take);
                        headerFilled += take;
                        if (headerFilled == 3 && header[0] == 0xEF && header[1] == 0xBB && header[2] == 0xBF)
                        {
                            hasBom = true;
                        }
                    }

                    for (int i = startIdx; i < bytesRead; i++)
                    {
                        byte b = buffer[i];
                        if (prevWasCr && b != 0x0A)
                        {
                            hasLoneCr = true;
                            break;
                        }
                        prevWasCr = (b == 0x0D);
                        lastByte = b;
                    }

                    totalRead += bytesRead;
                    if (hasLoneCr)
                        break;
                }

                if (totalRead == 0)
                    return false;

                if (prevWasCr)
                    hasLoneCr = true;
            }

            bool missingTrailingNewline = lastByte != 0x0A;
            if (!hasBom && !hasLoneCr && !missingTrailingNewline)
                return false;

            string dir = Path.GetDirectoryName(filePath) ?? ".";
            string tmpPath = Path.Combine(dir, Path.GetFileName(filePath) + ".tmp." + Guid.NewGuid().ToString("N"));
            try
            {
                using (var sr = new StreamReader(filePath, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, bufferSize: 65536))
                using (var ws = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None, 65536))
                using (var sw = new StreamWriter(ws, Utf8NoBom, 65536) { NewLine = "\r\n" })
                {
                    string? line;
                    while ((line = sr.ReadLine()) != null)
                    {
                        sw.WriteLine(line);
                    }
                }

                File.Move(tmpPath, filePath, overwrite: true);
                return true;
            }
            catch
            {
                try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch { }
                throw;
            }
        }
        catch
        {
            return false;
        }
    }

    public static List<string> ReadAllLinesStreaming(string filePath, out int nonEmptyCount)
    {
        var lines = new List<string>();
        nonEmptyCount = 0;

        using var sr = new StreamReader(filePath, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, bufferSize: 65536);
        string? line;
        while ((line = sr.ReadLine()) != null)
        {
            lines.Add(line);
            if (!string.IsNullOrWhiteSpace(line))
                nonEmptyCount++;
        }

        return lines;
    }

    public static void WriteLinesNormalized(string filePath, IEnumerable<string> lines)
    {
        string? parent = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(parent))
            Directory.CreateDirectory(parent);

        using var fs = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.Read, 65536);
        using var sw = new StreamWriter(fs, Utf8NoBom, 65536) { NewLine = "\r\n" };
        foreach (var line in lines)
        {
            sw.WriteLine(line);
        }
    }

    public static int CountNonEmptyLines(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return 0;

        int count = 0;
        ReadOnlySpan<char> span = text.AsSpan();
        int i = 0;
        while (i < span.Length)
        {
            int lineStart = i;
            while (i < span.Length && span[i] != '\n' && span[i] != '\r')
                i++;

            if (i > lineStart)
                count++;

            if (i < span.Length)
            {
                if (span[i] == '\r' && i + 1 < span.Length && span[i + 1] == '\n')
                    i += 2;
                else
                    i++;
            }
        }
        return count;
    }

    public static int CountMatchingLines(string? text, string? query)
    {
        if (string.IsNullOrEmpty(text) || string.IsNullOrWhiteSpace(query))
            return 0;

        ReadOnlySpan<char> q = query.AsSpan().Trim();
        ReadOnlySpan<char> span = text.AsSpan();
        int matches = 0;
        int i = 0;
        while (i < span.Length)
        {
            int lineStart = i;
            while (i < span.Length && span[i] != '\n' && span[i] != '\r')
                i++;

            int len = i - lineStart;
            if (len > 0 && span.Slice(lineStart, len).Contains(q, StringComparison.OrdinalIgnoreCase))
                matches++;

            if (i < span.Length)
            {
                if (span[i] == '\r' && i + 1 < span.Length && span[i + 1] == '\n')
                    i += 2;
                else
                    i++;
            }
        }
        return matches;
    }

    public static int EstimateUtf8ByteCount(string? text)
    {
        return string.IsNullOrEmpty(text) ? 0 : Utf8NoBom.GetByteCount(text);
    }

    public static void RepairAllListsInDirectory(string? listsDir)
    {
        if (string.IsNullOrWhiteSpace(listsDir) || !Directory.Exists(listsDir))
            return;

        try
        {
            foreach (var file in Directory.GetFiles(listsDir, "*.txt"))
            {
                RepairFileIfCorrupted(file);
            }
        }
        catch { }
    }
}
