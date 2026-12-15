using Mono.Cecil;
using Mono.Cecil.Cil;

namespace Barohaka.Installer;

/// <summary>
/// Adds the Barohaka loader to a pristine game assembly (docs/adr/0001-load-through-a-guarded-loader.md).
/// The game gains one internal type, <c>Barotrauma.BarohakaLoader</c>, and one call to it at the end of a successful
/// start-up. The loader opens &lt;game&gt;/Barohaka/&lt;assembly&gt; by reflection inside a try/catch: a missing or broken
/// mod is reported on the console and the game carries on unmodded. No dependency is added to the game's manifests.
/// </summary>
public static class Patcher
{
    public const string LoaderType = "Barotrauma.BarohakaLoader";

    /// <summary>The loader the mod added under its former name (Baroraka, up to 0.4.56).</summary>
    public const string FormerLoaderType = "Barotrauma.BarorakaLoader";
    public const string DahakaMarkerType = "Barotrauma.DahakaIntegratedMarker";

    /// <summary>Which game executable an assembly belongs to.</summary>
    public enum Side { Client, Server }

    /// <summary>True when the assembly already carries a loader (ours or Dahaka's): it is not pristine.</summary>
    public static bool IsPatched(string assemblyPath, out string? by)
    {
        using AssemblyDefinition assembly = AssemblyDefinition.ReadAssembly(assemblyPath);
        by = assembly.MainModule.GetType(LoaderType) is not null ? "Barohaka"
            : assembly.MainModule.GetType(FormerLoaderType) is not null ? "Baroraka (Barohaka's former name)"
            : assembly.MainModule.GetType(DahakaMarkerType) is not null ? "Dahaka"
            : null;
        return by is not null;
    }

    /// <summary>Game version of an assembly (its AssemblyInformationalVersion, or its version).</summary>
    public static string VersionOf(string assemblyPath)
    {
        using AssemblyDefinition assembly = AssemblyDefinition.ReadAssembly(assemblyPath);
        return assembly.Name.Version.ToString();
    }

    /// <summary>Patches <paramref name="source"/> into <paramref name="destination"/> (and its PDB, when there is one).</summary>
    public static void Patch(string source, string destination, Side side, string searchDirectory)
    {
        var resolver = new DefaultAssemblyResolver();
        resolver.AddSearchDirectory(searchDirectory);
        resolver.AddSearchDirectory(Path.GetDirectoryName(source)!);
        bool hasSymbols = File.Exists(Path.ChangeExtension(source, ".pdb"));
        var reading = new ReaderParameters
        {
            AssemblyResolver = resolver,
            ReadSymbols = hasSymbols,
            SymbolReaderProvider = hasSymbols ? new DefaultSymbolReaderProvider(throwIfNoSymbol: false) : null,
        };
        using AssemblyDefinition assembly = AssemblyDefinition.ReadAssembly(source, reading);
        ModuleDefinition module = assembly.MainModule;
        if (module.GetType(LoaderType) is not null || module.GetType(FormerLoaderType) is not null || module.GetType(DahakaMarkerType) is not null)
        {
            throw new InvalidOperationException($"{source} is already patched; patch only a pristine assembly");
        }

        MethodDefinition start = AddLoader(module);
        string modAssembly = side == Side.Client ? "Barohaka.Client.dll" : "Barohaka.Server.dll";
        TypeDefinition gameMain = module.GetType("Barotrauma.GameMain") ?? throw new InvalidOperationException("Barotrauma.GameMain not found");
        if (side == Side.Client)
        {
            InjectAfterHasLoaded(gameMain, start, modAssembly);
        }
        else
        {
            InjectBeforeReturn(gameMain, "Init", start, modAssembly);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        assembly.Write(destination, new WriterParameters
        {
            WriteSymbols = hasSymbols,
            SymbolWriterProvider = hasSymbols ? new DefaultSymbolWriterProvider() : null,
        });
    }

    // Client: GameMain.Load runs on the loading thread; "HasLoaded = true" is reached only when loading succeeded.
    private static void InjectAfterHasLoaded(TypeDefinition gameMain, MethodDefinition start, string modAssembly)
    {
        MethodDefinition load = gameMain.Methods.Single(m => m.Name == "Load" && !m.HasParameters);
        Instruction anchor = load.Body.Instructions.Single(i =>
            i.OpCode == OpCodes.Call && i.Operand is MethodReference m && m.Name == "set_HasLoaded");
        ILProcessor il = load.Body.GetILProcessor();
        Instruction call = il.Create(OpCodes.Call, start);
        il.InsertAfter(anchor, call);
        il.InsertAfter(anchor, il.Create(OpCodes.Ldstr, modAssembly));
    }

    // Server: GameMain.Init has a single exit; the call goes right before it, and branches to the exit go through it.
    private static void InjectBeforeReturn(TypeDefinition gameMain, string methodName, MethodDefinition start, string modAssembly)
    {
        MethodDefinition method = gameMain.Methods.Single(m => m.Name == methodName && !m.HasParameters);
        Instruction[] returns = method.Body.Instructions.Where(i => i.OpCode == OpCodes.Ret).ToArray();
        if (returns.Length != 1)
        {
            throw new InvalidOperationException($"GameMain.{methodName} has {returns.Length} exits; expected 1");
        }
        ILProcessor il = method.Body.GetILProcessor();
        Instruction first = il.Create(OpCodes.Ldstr, modAssembly);
        il.InsertBefore(returns[0], first);
        il.InsertBefore(returns[0], il.Create(OpCodes.Call, start));
        foreach (Instruction instruction in method.Body.Instructions)
        {
            if (instruction.Operand == returns[0] && instruction != first)
            {
                instruction.Operand = first;
            }
        }
    }

    /// <summary>
    /// Emits <c>static void Start(string assembly)</c>:
    /// <code>
    /// try { Assembly.LoadFrom(Path.Combine(Path.Combine(AppContext.BaseDirectory, "Barohaka"), assembly))
    ///           .GetType("Barohaka.Entry", true).GetMethod("Start").Invoke(null, null); }
    /// catch (Exception e) { Console.Error.WriteLine(string.Concat("[Barohaka] did not start: ", e.ToString())); }
    /// </code>
    /// Every reference is built against the game's own framework references, never the installer's runtime.
    /// </summary>
    private static MethodDefinition AddLoader(ModuleDefinition module)
    {
        var refs = new FrameworkReferences(module);
        var loader = new TypeDefinition("Barotrauma", "BarohakaLoader",
            TypeAttributes.NotPublic | TypeAttributes.Abstract | TypeAttributes.Sealed | TypeAttributes.BeforeFieldInit,
            module.TypeSystem.Object);
        module.Types.Add(loader);

        var start = new MethodDefinition("Start", MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig, module.TypeSystem.Void);
        start.Parameters.Add(new ParameterDefinition("assembly", ParameterAttributes.None, module.TypeSystem.String));
        loader.Methods.Add(start);

        TypeReference exception = refs.Type("System.Runtime", "System", "Exception");
        var caught = new VariableDefinition(exception);
        start.Body.Variables.Add(caught);
        start.Body.InitLocals = true;

        TypeReference assemblyType = refs.Type("System.Runtime", "System.Reflection", "Assembly");
        TypeReference typeType = refs.Type("System.Runtime", "System", "Type");
        TypeReference methodInfo = refs.Type("System.Runtime", "System.Reflection", "MethodInfo");
        TypeReference methodBase = refs.Type("System.Runtime", "System.Reflection", "MethodBase");
        TypeReference textWriter = refs.Type("System.Runtime", "System.IO", "TextWriter");
        TypeReference objectArray = new ArrayType(module.TypeSystem.Object);

        MethodReference baseDirectory = refs.Static(refs.Type("System.Runtime", "System", "AppContext"), "get_BaseDirectory", module.TypeSystem.String);
        MethodReference combine = refs.Static(refs.Type("System.Runtime", "System.IO", "Path"), "Combine", module.TypeSystem.String, module.TypeSystem.String, module.TypeSystem.String);
        MethodReference loadFrom = refs.Static(assemblyType, "LoadFrom", assemblyType, module.TypeSystem.String);
        MethodReference getType = refs.Instance(assemblyType, "GetType", typeType, module.TypeSystem.String, module.TypeSystem.Boolean);
        MethodReference getMethod = refs.Instance(typeType, "GetMethod", methodInfo, module.TypeSystem.String);
        MethodReference invoke = refs.Instance(methodBase, "Invoke", module.TypeSystem.Object, module.TypeSystem.Object, objectArray);
        MethodReference consoleError = refs.Static(refs.Type("System.Console", "System", "Console"), "get_Error", textWriter);
        MethodReference toString = refs.Instance(module.TypeSystem.Object, "ToString", module.TypeSystem.String);
        // string.Concat(string, string): return type first, then the two parameters.
        MethodReference concat = refs.Static(module.TypeSystem.String, "Concat", module.TypeSystem.String, module.TypeSystem.String, module.TypeSystem.String);
        MethodReference writeLine = refs.Instance(textWriter, "WriteLine", module.TypeSystem.Void, module.TypeSystem.String);

        ILProcessor il = start.Body.GetILProcessor();
        Instruction end = il.Create(OpCodes.Ret);

        Instruction tryStart = il.Create(OpCodes.Call, baseDirectory);
        il.Append(tryStart);
        il.Emit(OpCodes.Ldstr, "Barohaka");
        il.Emit(OpCodes.Call, combine);
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Call, combine);
        il.Emit(OpCodes.Call, loadFrom);
        il.Emit(OpCodes.Ldstr, "Barohaka.Entry");
        il.Emit(OpCodes.Ldc_I4_1);
        il.Emit(OpCodes.Callvirt, getType);
        il.Emit(OpCodes.Ldstr, "Start");
        il.Emit(OpCodes.Callvirt, getMethod);
        il.Emit(OpCodes.Ldnull);
        il.Emit(OpCodes.Ldnull);
        il.Emit(OpCodes.Callvirt, invoke);
        il.Emit(OpCodes.Pop);
        il.Emit(OpCodes.Leave, end);

        Instruction handlerStart = il.Create(OpCodes.Stloc, caught);
        il.Append(handlerStart);
        il.Emit(OpCodes.Call, consoleError);
        il.Emit(OpCodes.Ldstr, "[Barohaka] did not start: ");
        il.Emit(OpCodes.Ldloc, caught);
        il.Emit(OpCodes.Callvirt, toString);
        il.Emit(OpCodes.Call, concat);
        il.Emit(OpCodes.Callvirt, writeLine);
        il.Emit(OpCodes.Leave, end);
        il.Append(end);

        start.Body.ExceptionHandlers.Add(new ExceptionHandler(ExceptionHandlerType.Catch)
        {
            CatchType = exception,
            TryStart = tryStart,
            TryEnd = handlerStart,
            HandlerStart = handlerStart,
            HandlerEnd = end,
        });
        return start;
    }

    /// <summary>Builds type and method references against the framework assemblies the game itself references.</summary>
    private sealed class FrameworkReferences(ModuleDefinition module)
    {
        public TypeReference Type(string assembly, string ns, string name) => new(ns, name, module, Scope(assembly));

        public MethodReference Static(TypeReference type, string name, TypeReference returns, params TypeReference[] parameters) =>
            Method(type, name, returns, hasThis: false, parameters);

        public MethodReference Instance(TypeReference type, string name, TypeReference returns, params TypeReference[] parameters) =>
            Method(type, name, returns, hasThis: true, parameters);

        private static MethodReference Method(TypeReference type, string name, TypeReference returns, bool hasThis, TypeReference[] parameters)
        {
            var method = new MethodReference(name, returns, type) { HasThis = hasThis };
            foreach (TypeReference parameter in parameters)
            {
                method.Parameters.Add(new ParameterDefinition(parameter));
            }
            return method;
        }

        private AssemblyNameReference Scope(string assembly)
        {
            AssemblyNameReference? existing = module.AssemblyReferences.FirstOrDefault(r => r.Name == assembly);
            if (existing is not null)
            {
                return existing;
            }
            // Same version and key as System.Runtime: both are framework facades of the game's .NET.
            AssemblyNameReference runtime = module.AssemblyReferences.First(r => r.Name == "System.Runtime");
            var added = new AssemblyNameReference(assembly, runtime.Version) { PublicKeyToken = runtime.PublicKeyToken };
            module.AssemblyReferences.Add(added);
            return added;
        }
    }
}
