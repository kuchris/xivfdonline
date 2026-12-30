using System;
using System.IO;
using Dalamud.Plugin.Services;

namespace XivFdOnline;

/// <summary>
///     A small log of its own, because Dalamud stops writing to its log once that file is full.
///     Holds counts only, no friend names.
/// </summary>
public sealed class StatusLog(string directory, IPluginLog log)
{
    private const long MaxBytes = 200_000;
    private readonly string path = Path.Combine(directory, "status.log");
    private bool failed;

    public void Write(string text)
    {
        if (this.failed)
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(directory);
            if (File.Exists(this.path) && new FileInfo(this.path).Length > MaxBytes)
            {
                File.Delete(this.path);
            }

            File.AppendAllText(this.path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {text}{Environment.NewLine}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            this.failed = true;
            log.Warning(ex, "Could not write status.log.");
        }
    }
}
