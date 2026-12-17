using Barohaka.Core.Aim;
using Barohaka.Core.Relations;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class PathRulesTests
{
    [Test]
    public static void WhatAShotEndsOn_ByRelation()
    {
        Check.Equal(PathEnd.HostileSubmarine, PathRules.OfSubmarine(Relation.Hostile));
        Check.Equal(PathEnd.OwnSubmarine, PathRules.OfSubmarine(Relation.Friendly), "the own side's hull: always a warning");
        Check.Equal(PathEnd.Submarine, PathRules.OfSubmarine(Relation.Neutral));
        Check.Equal(PathEnd.HostileCharacter, PathRules.OfCharacter(dead: false, Relation.Hostile));
        Check.Equal(PathEnd.Character, PathRules.OfCharacter(dead: false, Relation.Friendly), "crew: hold fire");
        Check.Equal(PathEnd.Character, PathRules.OfCharacter(dead: false, Relation.Neutral));
        Check.Equal(PathEnd.Body, PathRules.OfCharacter(dead: true, Relation.Hostile), "a body stops the round for nothing");
    }

    [Test]
    public static void AHeldRound_DoesNotBreachTheOwnHull()
    {
        Check.Equal(PathEnd.Submarine, PathRules.ForHand(PathEnd.OwnSubmarine), "inside, the own walls are walls");
        Check.Equal(PathEnd.HostileCharacter, PathRules.ForHand(PathEnd.HostileCharacter));
    }

    [Test]
    public static void MeetingSomethingPastDeactivation_IsNoHit()
    {
        Check.Equal(PathEnd.Terrain, PathRules.Settle(PathEnd.HostileSubmarine, lastIndex: 9, reachIndex: 5), "harmless by then");
        Check.Equal(PathEnd.HostileSubmarine, PathRules.Settle(PathEnd.HostileSubmarine, lastIndex: 5, reachIndex: 5));
        Check.Equal(PathEnd.Horizon, PathRules.Settle(PathEnd.Horizon, lastIndex: 9, reachIndex: 5), "nothing met stays nothing");
    }

    [Test]
    public static void ReachIndex_IsTheLastPointStillDealingDamage()
    {
        float[] times = [0f, 0.5f, 1f, 1.5f, 2f];
        Check.Equal(2, PathRules.ReachIndex(times, reachSeconds: 1.2f, horizonSeconds: 12f, fused: false));
        Check.Equal(int.MaxValue, PathRules.ReachIndex(times, reachSeconds: 12f, horizonSeconds: 12f, fused: false), "reaches the horizon");
        Check.Equal(int.MaxValue, PathRules.ReachIndex(times, reachSeconds: 1.2f, horizonSeconds: 12f, fused: true), "a fused path ends at its burst");
        Check.Equal(int.MaxValue, PathRules.ReachIndex(times, reachSeconds: 3f, horizonSeconds: 12f, fused: false), "the sample ends first");
    }

    [Test]
    public static void ARoundBursts_WhereItEnds_OrAtItsFuse()
    {
        Check.True(PathRules.Bursts(PathEnd.Terrain, blastRadius: 2f, burstReach: 0f), "an explosive shell on a wall");
        Check.False(PathRules.Bursts(PathEnd.Horizon, blastRadius: 2f, burstReach: 0f), "flying on: no blast yet");
        Check.True(PathRules.Bursts(PathEnd.Horizon, blastRadius: 0f, burstReach: 3f), "a fused round bursts in open water");
        Check.False(PathRules.Bursts(PathEnd.HostileSubmarine, blastRadius: 0f, burstReach: 3f), "a fused round met before its fuse: no blast");
    }

    [Test]
    public static void TheGuidesHullMetInFlight_IsNeverTheOwnHull()
    {
        Check.Equal(PathEnd.HostileSubmarine, PathRules.OfGhost(Relation.Hostile));
        Check.Equal(PathEnd.Submarine, PathRules.OfGhost(Relation.Friendly), "a friendly target's hull is not the own hull's warning");
        Check.Equal(PathEnd.Submarine, PathRules.OfGhost(Relation.Neutral));
    }
}
