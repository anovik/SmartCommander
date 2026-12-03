using System.IO;
using System.Threading.Tasks;

namespace SmartCommander.Services;

// Reads a file for the built-in text view. Direct I/O like ArchiveService / ChecksumService: the
// viewer always gets a local path (FTP files are viewed from a downloaded copy).
public static class ViewerTextReader
{
    // The whole file is held in the text editor, so larger files aren't shown as text.
    public const long MaxTextSize = 128L * 1024 * 1024;

    // Null when the file is larger than MaxTextSize.
    public static Task<string?> ReadAsync(string path)
    {
        return Task.Run(async () =>
        {
            if (new FileInfo(path).Length > MaxTextSize)
            {
                return null;
            }
            return (string?)await File.ReadAllTextAsync(path);
        });
    }
}
