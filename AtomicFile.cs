using System.Text;

namespace AutoCamBrightness;

/// <summary>
/// Provides atomic text file writes via a temporary sibling file and replacement.
/// </summary>
internal static class AtomicFile
{
    public static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    public static void WriteAllText(string path, string text) =>
        WriteAllText(path, text, Utf8NoBom);

    public static void WriteAllText(string path, string text, Encoding encoding)
    {
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        string tmpPath = path + ".tmp";
        try
        {
            File.WriteAllText(tmpPath, text, encoding);
            File.Move(tmpPath, path, overwrite: true);
        }
        catch
        {
            try
            {
                if (File.Exists(tmpPath))
                {
                    File.Delete(tmpPath);
                }
            }
            catch
            {
                // Ignore cleanup failure
            }
            throw;
        }
    }
}
