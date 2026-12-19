namespace Barohaka.Client.Presentation.Tactical;

/// <summary>What a tactical display includes.</summary>
/// <param name="HostileLabels">Hostile submarines get a diamond with name and distance, and an edge mark when outside.</param>
/// <param name="Damage">The player's side: wall openings and damaged sections at any range, the doors are the floor plan's.</param>
/// <param name="Trails">Rounds in flight (their real curve) and instant rays.</param>
/// <param name="TerrainFill">Solid terrain filled by kind (rock, sea floor, ice, islands) under its edges.</param>
/// <param name="Rooms">Floor plans (walls, rooms, doors) for structures big enough on screen; outlines for the rest.</param>
/// <param name="Corpses">A faint skull where a human body lies.</param>
/// <param name="Pings">Sonar pings and the water they reach (not on the sonar's own display: the game draws its ping there).</param>
internal readonly record struct TacticalLayers(bool Terrain, bool Rooms, bool Outlines, bool Contacts, bool Objectives, bool SelfMarker, bool Hazards = true, bool HostileLabels = false, bool Damage = false, bool Trails = false, bool TerrainFill = false, bool Corpses = false, bool Pings = false);
