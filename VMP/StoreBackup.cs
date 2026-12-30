using System;
using System.IO;

namespace VMP;

/// <summary>
/// Safety helpers for the JSON stores. A store that cannot read its file starts empty, and
/// its next save would overwrite the file; <see cref="Preserve"/> keeps a copy first.
/// </summary>
internal static class StoreBackup
{
    /// <summary>Copies a file that could not be read to "name.yyyyMMdd-HHmmss.bad". Never throws.</summary>
    public static void Preserve(string file)
    {
        try
        {
            if (File.Exists(file))
                File.Copy(file, file + "." + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".bad", overwrite: true);
        }
        catch (Exception)
        {
            // The copy is a bonus; the store still works without it.
        }
    }

    /// <summary>A temp file name per process, so two running copies never write the same temp file.</summary>
    public static string TempName(string file) => file + "." + Environment.ProcessId + ".tmp";
}
