using Barohaka.Installer;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace Barohaka.InstallerTests;

/// <summary>
/// A throw-away game folder: Barotrauma.dll and DedicatedServer.dll shaped like the real ones where the patcher looks
/// (GameMain.Load with set_HasLoaded, GameMain.Init with one return), manifests, and built mod files.
/// </summary>
public sealed class FakeGame : IDisposable
{
    public FakeGame()
    {
        Root = Path.Combine(Path.GetTempPath(), "barohaka-installer-" + Guid.NewGuid().ToString("N"));
        Repository = Path.Combine(Root, "LocalMods", "Barohaka");
        Directory.CreateDirectory(Path.Combine(Repository, "build", "Client"));
        Directory.CreateDirectory(Path.Combine(Repository, "build", "Server"));
        WriteGame("1.15.38.1");
        foreach (string name in Layout.ModFiles)
        {
            string side = name.StartsWith("Barohaka.Client", StringComparison.Ordinal) ? "Client" : "Server";
            string path = Path.Combine(Repository, "build", side, name);
            if (name.EndsWith(".dll", StringComparison.Ordinal))
            {
                WriteBuilt(path, Path.GetFileNameWithoutExtension(name), "Special"); // what barohaka install builds
            }
            else
            {
                File.WriteAllText(path, "mod " + name);
            }
        }
        Output = new StringWriter();
        Operations = new Operations(new Layout(Repository), Output, runningGame: () => Running);
    }

    public string Root { get; }
    public string Repository { get; }
    public StringWriter Output { get; }
    public Operations Operations { get; }

    /// <summary>The game process the installer sees running (null: none), independent of the real machine.</summary>
    public string? Running { get; set; }

    public string Game(string name) => Path.Combine(Root, name);

    /// <summary>Writes pristine game assemblies of <paramref name="version"/> (a Steam update writes new ones).</summary>
    public void WriteGame(string version)
    {
        WriteAssembly(Game("Barotrauma.dll"), "Barotrauma", version, client: true);
        WriteAssembly(Game("DedicatedServer.dll"), "DedicatedServer", version, client: false);
        File.WriteAllText(Game("Barotrauma.deps.json"), "{\"v\":\"" + version + "\"}");
        File.WriteAllText(Game("DedicatedServer.deps.json"), "{\"v\":\"" + version + "\"}");
    }

    /// <summary>A built mod assembly carrying the edition the build marks it with (docs/adr/0015).</summary>
    private static void WriteBuilt(string path, string name, string edition, string? monoGame = null)
    {
        var assembly = AssemblyDefinition.CreateAssembly(new AssemblyNameDefinition(name, new Version(9, 9, 9, 0)), name, ModuleKind.Dll);
        ModuleDefinition module = assembly.MainModule;
        var runtime = new AssemblyNameReference("System.Runtime", new Version(8, 0, 0, 0));
        module.AssemblyReferences.Add(runtime);
        if (monoGame is not null)
        {
            module.AssemblyReferences.Add(new AssemblyNameReference(monoGame, new Version(3, 7, 0, 0)));
        }
        module.AssemblyReferences.Add(new AssemblyNameReference("Barotrauma", new Version(1, 15, 38, 1)));
        var constructor = new MethodReference(".ctor", module.TypeSystem.Void,
            new TypeReference("System.Reflection", "AssemblyMetadataAttribute", module, runtime)) { HasThis = true };
        constructor.Parameters.Add(new ParameterDefinition(module.TypeSystem.String));
        constructor.Parameters.Add(new ParameterDefinition(module.TypeSystem.String));
        var metadata = new CustomAttribute(constructor);
        metadata.ConstructorArguments.Add(new CustomAttributeArgument(module.TypeSystem.String, "Edition"));
        metadata.ConstructorArguments.Add(new CustomAttributeArgument(module.TypeSystem.String, edition));
        assembly.CustomAttributes.Add(metadata);
        assembly.Write(path);
    }

    private static void WriteAssembly(string path, string name, string version, bool client)
    {
        var assembly = AssemblyDefinition.CreateAssembly(new AssemblyNameDefinition(name, Version.Parse(version)), name, ModuleKind.Dll);
        ModuleDefinition module = assembly.MainModule;
        var runtime = new AssemblyNameReference("System.Runtime", new Version(8, 0, 0, 0)) { PublicKeyToken = [0xb0, 0x3f, 0x5f, 0x7f, 0x11, 0xd5, 0x0a, 0x3a] };
        module.AssemblyReferences.Add(runtime);
        var gameMain = new TypeDefinition("Barotrauma", "GameMain", TypeAttributes.Public | TypeAttributes.Class, module.TypeSystem.Object);
        module.Types.Add(gameMain);
        var setter = new MethodDefinition("set_HasLoaded", MethodAttributes.Public, module.TypeSystem.Void);
        setter.Parameters.Add(new ParameterDefinition(module.TypeSystem.Boolean));
        setter.Body.GetILProcessor().Emit(OpCodes.Ret);
        gameMain.Methods.Add(setter);
        var method = new MethodDefinition(client ? "Load" : "Init", MethodAttributes.Public, module.TypeSystem.Void);
        ILProcessor il = method.Body.GetILProcessor();
        if (client)
        {
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ldc_I4_1);
            il.Emit(OpCodes.Call, setter);
        }
        il.Emit(OpCodes.Ret);
        gameMain.Methods.Add(method);
        assembly.Write(path);
    }

    /// <summary>
    /// Replaces the built client with a real assembly of <paramref name="edition"/> that references the Linux MonoGame, as
    /// the real build does: the mod-list package reads it to make the Windows copy.
    /// </summary>
    public string WriteBuiltClient(string edition = "Public")
    {
        string path = Path.Combine(Repository, "build", "Client", "Barohaka.Client.dll");
        WriteBuilt(path, "Barohaka.Client", edition, ModPackage.LinuxMonoGame);
        File.WriteAllText(Path.Combine(Repository, "LICENSE"), "MIT License");
        // The package's content is the repository's own (the headset and its texts).
        string visor = Barohaka.Tests.Fixtures.Repo.Path("content", "visor");
        foreach (string file in Directory.EnumerateFiles(visor, "*", SearchOption.AllDirectories))
        {
            string copy = Path.Combine(Repository, "content", "visor", Path.GetRelativePath(visor, file));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy, overwrite: true);
        }
        return path;
    }

    /// <summary>Replaces the built server part with a real assembly of <paramref name="edition"/> (the package carries it, docs/adr/0016).</summary>
    public string WriteBuiltServer(string edition = "Public")
    {
        string path = Path.Combine(Repository, "build", "Server", "Barohaka.Server.dll");
        WriteBuilt(path, "Barohaka.Server", edition);
        return path;
    }

    /// <summary>
    /// Makes the game look as the mod left it under its former name (Baroraka, up to 0.4.56): both assemblies carrying
    /// that loader, its folder with its files, and its install record over all of them.
    /// </summary>
    public void WriteFormerInstall(string modVersion)
    {
        var files = new Dictionary<string, string>();
        foreach (string dll in new[] { "Barotrauma.dll", "DedicatedServer.dll" })
        {
            string path = Game(dll), patched = path + ".former";
            using (AssemblyDefinition assembly = AssemblyDefinition.ReadAssembly(path))
            {
                assembly.MainModule.Types.Add(new TypeDefinition("Barotrauma", "BarorakaLoader", TypeAttributes.NotPublic | TypeAttributes.Class, assembly.MainModule.TypeSystem.Object));
                assembly.Write(patched);
            }
            File.Move(patched, path, overwrite: true);
            files[dll] = Files.Hash(path)!;
        }
        Directory.CreateDirectory(Game("Baroraka"));
        foreach (string name in new[] { "Baroraka.Client.dll", "Baroraka.Server.dll" })
        {
            File.WriteAllText(Game(Path.Combine("Baroraka", name)), "former " + name);
            files["Baroraka/" + name] = Files.Hash(Game(Path.Combine("Baroraka", name)))!;
        }
        Files.WriteJson(Game(Path.Combine("Baroraka", "install.json")), new InstallRecord("1.15.38.1", modVersion, DateTimeOffset.UtcNow, files));
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}
