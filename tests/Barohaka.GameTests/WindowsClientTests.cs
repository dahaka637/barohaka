using System.Reflection;
using Barohaka.Packager;
using Barohaka.Tests.Fixtures;
using Barohaka.Tests.Runner;
using Mono.Cecil;

namespace Barohaka.GameTests;

/// <summary>
/// The mod-list package's Windows client (ADR-0013) against a Windows-shaped game: the game's own MonoGame under the
/// Windows name, Barotrauma.dll referencing it as the Windows game does. Every reference of the retargeted client must
/// resolve there. What this cannot see is a member the real Windows MonoGame lacks; the start-up check reports those.
/// </summary>
public static class WindowsClientTests
{
    [Test]
    public static void RetargetedClient_ResolvesEveryReferenceInAWindowsShapedGame()
    {
        string game = Path.GetFullPath(Path.Combine(Repo.Root, "..", ".."));
        string folder = Path.Combine(Path.GetTempPath(), "barohaka-windows-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            using (AssemblyDefinition monoGame = AssemblyDefinition.ReadAssembly(Repo.Path(".gameref", ModPackage.LinuxMonoGame + ".dll")))
            {
                monoGame.Name.Name = ModPackage.WindowsMonoGame;
                monoGame.Write(Path.Combine(folder, ModPackage.WindowsMonoGame + ".dll"));
            }
            string[] gameFolders = [Repo.Path(".gameref"), game];
            ModPackage.Retarget(Repo.Path(".gameref", "Barotrauma.dll"), Path.Combine(folder, "Barotrauma.dll"),
                ModPackage.LinuxMonoGame, ModPackage.WindowsMonoGame, gameFolders);
            ModPackage.Retarget(Repo.Path("build", "Client", "Barohaka.Client.dll"), Path.Combine(folder, "Barohaka.Client.dll"),
                ModPackage.LinuxMonoGame, ModPackage.WindowsMonoGame, gameFolders);

            var windows = new GameContext("windows", folder);
            windows.Load("Barotrauma.dll");
            Assembly client = windows.Load("Barohaka.Client.dll");
            MethodInfo run = client.GetType("Barohaka.Platform.LinkCheck", throwOnError: true)!.GetMethod("Run", BindingFlags.Public | BindingFlags.Static)!;
            object?[] arguments = [client, 0, 0];
            var missing = (List<string>)run.Invoke(null, arguments)!;
            Check.Equal(0, missing.Count, string.Join("; ", missing));
            Check.AtLeast(1f, (int)arguments[1]!, "the check actually walked the references");
            // The game's own Barotrauma.dll is retargeted too, so the Windows MonoGame is what any drawing code meets.
            windows.Load("Barotrauma.dll").GetType("Barotrauma.GUI", throwOnError: true)!.GetMethods();
            Check.True(windows.Assemblies.Any(a => a.GetName().Name == ModPackage.WindowsMonoGame), "the Windows MonoGame was used");
            Check.False(windows.Assemblies.Any(a => a.GetName().Name == ModPackage.LinuxMonoGame), "the Linux MonoGame was not");
        }
        finally
        {
            try
            {
                Directory.Delete(folder, recursive: true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
