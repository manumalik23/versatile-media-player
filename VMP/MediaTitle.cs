using System.IO;
using System.Text.RegularExpressions;

namespace VMP;

/// <summary>Turns a file name into the title shown to the user.</summary>
internal static class MediaTitle
{
    // "IronMan.2008.1080p.Hindi.mkv" and "Yes Man 2008 1080p BluRay.mkv" become "IronMan (2008)" and
    // "Yes Man (2008)"; plain names stay as they are. Dots count as spaces only in names without spaces.
    public static string Readable(string path)
    {
        string name = Path.GetFileNameWithoutExtension(path);
        if (!name.Contains(' '))
            name = name.Replace('.', ' ').Replace('_', ' ');
        name = name.Trim();
        Match year = Regex.Match(name, @"^(.+?)\s+\(?((?:19|20)\d\d)\)?(?:\s|$)");
        if (year.Success)
            return $"{year.Groups[1].Value} ({year.Groups[2].Value})";

        Match tag = Regex.Match(name, @"\s+(?:\d{3,4}p|4k|x26[45]|h26[45]|web|bluray|hdrip)\b", RegexOptions.IgnoreCase);
        return tag.Success ? name[..tag.Index] : name;
    }
}
