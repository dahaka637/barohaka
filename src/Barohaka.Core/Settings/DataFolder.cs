namespace Barohaka.Core.Settings;

/// <summary>
/// The mod's folder in the game's ModData (settings, loadouts, aim and throw logs). The mod was called Baroraka up to
/// 0.4.56: a folder under that name moves to the current one the first time the mod starts, unless the current one is
/// there already (then both stay as they are and nothing is overwritten).
/// </summary>
public static class DataFolder
{
    /// <summary>The folder's name under ModData.</summary>
    public const string Name = "Barohaka";

    /// <summary>The folder's name up to 0.4.56.</summary>
    public const string FormerName = "Baroraka";

    /// <summary>What <see cref="AdoptFormer"/> found.</summary>
    public enum Adoption
    {
        /// <summary>No folder under the former name.</summary>
        Nothing,

        /// <summary>The former folder became the current one.</summary>
        Moved,

        /// <summary>Both exist: the current one is used, the former one left alone.</summary>
        BothKept,
    }

    /// <summary>Moves &lt;modData&gt;/Baroraka to &lt;modData&gt;/Barohaka when only the former exists.</summary>
    public static Adoption AdoptFormer(string modData)
    {
        string former = Path.Combine(modData, FormerName), current = Path.Combine(modData, Name);
        if (!Directory.Exists(former))
        {
            return Adoption.Nothing;
        }
        if (Directory.Exists(current))
        {
            return Adoption.BothKept;
        }
        Directory.Move(former, current);
        return Adoption.Moved;
    }
}
