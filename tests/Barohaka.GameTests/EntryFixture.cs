namespace Barohaka;

/// <summary>Stand-in for the mod's entry point, found by the patched loader in <c>LoaderTests</c>.</summary>
public static class Entry
{
    public static int Calls;

    public static void Start() => Calls++;
}
