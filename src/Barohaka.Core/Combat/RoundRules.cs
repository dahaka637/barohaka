using Barohaka.Core.Relations;

namespace Barohaka.Core.Combat;

/// <summary>Who fired a round, decided when it was launched (entering a hull does not change it).</summary>
public enum RoundSource : byte
{
    /// <summary>Anyone else: neutrals, nobody.</summary>
    Other,

    /// <summary>The player or the own side.</summary>
    Own,

    /// <summary>A hostile.</summary>
    Hostile,
}

/// <summary>The rules of rounds in flight (the tracers, the map's tracks).</summary>
public static class RoundRules
{
    /// <summary>
    /// Who fired: the player's own; a turret by its submarine (the own one or the own team's is own, a hostile one hostile,
    /// a friendly one own), and on a neutral one (or a place) by whoever operates it; a held weapon by its user.
    /// </summary>
    public static RoundSource Source(bool fromMe, bool turretOfOwnSide, Relation? turretSub, Relation? user)
    {
        if (fromMe || turretOfOwnSide)
        {
            return RoundSource.Own;
        }
        switch (turretSub)
        {
            case Relation.Hostile:
                return RoundSource.Hostile;
            case Relation.Friendly:
                return RoundSource.Own;
        }
        return user switch
        {
            Relation.Friendly => RoundSource.Own,
            Relation.Hostile => RoundSource.Hostile,
            _ => RoundSource.Other,
        };
    }

    /// <summary>A heavy round (3 kg and up, a railgun shell): a thicker trail that lasts longer.</summary>
    public static bool Heavy(float mass, bool railgun) => mass >= 3f || railgun;
}
