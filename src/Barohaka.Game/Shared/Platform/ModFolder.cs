using Barotrauma;

namespace Barohaka.Platform;

/// <summary>Where the mod keeps its files: &lt;save folder&gt;/ModData/Barohaka (the 2.0.x's folder).</summary>
internal static class ModFolder
{
    public static string Path => System.IO.Path.Combine(SaveUtil.DefaultSaveFolder, "ModData", "Barohaka");

    public static string File(string name) => System.IO.Path.Combine(Path, name);

    /// <summary>
    /// A file of the mod's own package (its sounds), by its path in it: the package is the folder above the plugin's DLL
    /// that holds filelist.xml (the game loads the plugin from its path in the package). Null when not found.
    /// </summary>
    public static string? PackageFile(System.Reflection.Assembly self, string relative)
    {
        for (string? folder = System.IO.Path.GetDirectoryName(self.Location); folder is not null; folder = System.IO.Path.GetDirectoryName(folder))
        {
            if (System.IO.File.Exists(System.IO.Path.Combine(folder, "filelist.xml")))
            {
                string file = System.IO.Path.Combine(folder, relative);
                return System.IO.File.Exists(file) ? file : null;
            }
        }
        return null;
    }
}
