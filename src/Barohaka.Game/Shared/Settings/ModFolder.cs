using Barohaka.Core.Settings;
using Barotrauma;

namespace Barohaka.Settings;

/// <summary>Where the mod keeps its files: &lt;save folder&gt;/ModData/Barohaka (settings, loadouts, logs).</summary>
internal static class ModFolder
{
    public static string ModData => System.IO.Path.Combine(SaveUtil.DefaultSaveFolder, "ModData");

    public static string Path => System.IO.Path.Combine(ModData, DataFolder.Name);

    public static string File(string name) => System.IO.Path.Combine(Path, name);
}
