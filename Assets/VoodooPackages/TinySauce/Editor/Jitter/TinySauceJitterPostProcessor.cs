using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Mono.Cecil;
using Mono.Cecil.Cil;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Voodoo.Runtime.Jitter
{
    /// <summary>
    /// Rewrites all compiled player assemblies after script compilation and before IL2CPP.
    /// Definitions and callers therefore receive identical opaque names.
    /// </summary>
    internal sealed class TinySauceJitterPostProcessor : IPostBuildPlayerScriptDLLs, IPreprocessBuildWithReport, IPostprocessBuildWithReport
    {
        // The isolated build runner changes the asmdef before Unity compiles.
        // The source Editor retains the project-facing assembly identity.
        internal static string TargetAssembly
        {
            get
            {
                string name = Environment.GetEnvironmentVariable("TINYSAUCE_JITTER_ASSEMBLY");
                if (string.IsNullOrEmpty(name)) return "TinySauce";
                if (!Regex.IsMatch(name, @"^A[a-z2-7]{12}$"))
                    throw new BuildFailedException("Invalid staged Jitter assembly name.");
                return name;
            }
        }
        private const string OriginalFacade = "TinySauce";
        private static readonly string[] OwnedNamespacePrefixes =
        {
            "Voodoo.Tiny.Sauce",
            "Voodoo.Sauce",
            "Voodoo.Analytics",
            "VoodooPackages.TinySauce"
        };
        private const string DisableEnvironmentVariable = "TINYSAUCE_JITTER_DISABLE";
        private const string SeedEnvironmentVariable = "TINYSAUCE_JITTER_SEED";

        private const string BuildStateKey = "TinySauce.Jitter.BuildState";
        private const string IosAssetsRewrittenKey = "TinySauce.Jitter.IosAssetsRewritten";
        public int callbackOrder => 10000;

        public void OnPreprocessBuild(BuildReport report)
        {
            ValidateAssemblyBuild(report.summary.platform, IsDisabled());
            SessionState.SetString(BuildStateKey, IsDisabled() ? "disabled" : "pending");
            if (report.summary.platform == BuildTarget.iOS)
                SessionState.SetBool(IosAssetsRewrittenKey, false);
        }

        internal static void ValidateAssemblyBuild(BuildTarget target, bool disabled)
        {
            if (!disabled && target == BuildTarget.Android && TargetAssembly == "TinySauce")
                throw new BuildFailedException("Android assembly jitter was bypassed. Build or export through Unity's Build window " +
                    "or Editor/Jitter/Tools/build_android.py. Custom build scripts should call TinySauceJitterBuild.BuildSync. " +
                    "TINYSAUCE_JITTER_DISABLE=1 is available only for diagnostic builds.");
            if (!disabled && target == BuildTarget.iOS && TargetAssembly == "TinySauce")
                throw new BuildFailedException("iOS assembly jitter requires an isolated export. Use Unity's Build window " +
                    "or Editor/Jitter/Tools/build_android.py --target ios. Set TINYSAUCE_JITTER_DISABLE=1 for a diagnostic build.");
        }

        public void OnPostprocessBuild(BuildReport report)
        {
            RequireSuccessfulRewrite();
            if (report.summary.platform != BuildTarget.iOS || IsDisabled())
                return;

            RewriteSerializedAssets(report.summary.outputPath, "ios");
            SessionState.SetBool(IosAssetsRewrittenKey, true);
        }

        internal static void RequireSuccessfulIosAssetRewrite()
        {
            if (!SessionState.GetBool(IosAssetsRewrittenKey, false))
                throw new BuildFailedException("iOS serialized asset jitter did not complete.");
        }

        internal static void RewriteSerializedAssets(string output, string platform)
        {
            string python = Environment.GetEnvironmentVariable("TINYSAUCE_JITTER_PYTHON");
            string map = Environment.GetEnvironmentVariable("TINYSAUCE_JITTER_ASSET_MAP");
            if (string.IsNullOrEmpty(python) || string.IsNullOrEmpty(map) || !File.Exists(map))
                throw new BuildFailedException("Serialized asset jitter requires the isolated build runner and type map.");

            string packages = Environment.GetEnvironmentVariable("TINYSAUCE_JITTER_PYTHON_PACKAGES");
            string script = Path.GetFullPath("Assets/VoodooPackages/TinySauce/Editor/Jitter/Tools/rewrite_assets.py");
            var start = new System.Diagnostics.ProcessStartInfo(python,
                (string.IsNullOrEmpty(packages) ? "" : "-I -S ") +
                TinySauceJitterBuildWindow.Quote(script) + " --root " + TinySauceJitterBuildWindow.Quote(output) +
                " --map " + TinySauceJitterBuildWindow.Quote(map) + " --platform " + platform)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using (var process = System.Diagnostics.Process.Start(start))
            {
                var stdout = process.StandardOutput.ReadToEndAsync();
                var stderr = process.StandardError.ReadToEndAsync();
                if (!process.WaitForExit(300000))
                {
                    process.Kill();
                    throw new BuildFailedException("Serialized asset jitter timed out.");
                }
                if (process.ExitCode != 0)
                    throw new BuildFailedException("Serialized asset jitter failed: " + stderr.Result + stdout.Result);
                Debug.Log(stdout.Result);
            }
        }

        internal static void RequireSuccessfulRewrite()
        {
            ValidateBuildState(SessionState.GetString(BuildStateKey, "missing"));
        }

        internal static void ValidateBuildState(string state)
        {
            if (state != "complete" && state != "disabled")
                throw new BuildFailedException("Runtime jitter did not complete. Build rejected. " + state);
        }

        public void OnPostBuildPlayerScriptDLLs(BuildReport report)
        {
            try
            {
                RewritePlayerAssemblies(report);
            }
            catch (Exception exception)
            {
                SessionState.SetString(BuildStateKey, "failed: " + exception.Message);
                throw new BuildFailedException("Runtime jitter failed: " + exception);
            }
        }

        private static void RewritePlayerAssemblies(BuildReport report)
        {
            if (IsDisabled())
            {
                SessionState.SetString(BuildStateKey, "disabled");
                Debug.Log("[RuntimeJitter] Disabled by TINYSAUCE_JITTER_DISABLE.");
                return;
            }

            string seed = Environment.GetEnvironmentVariable(SeedEnvironmentVariable);
            if (string.IsNullOrEmpty(seed))
                seed = Guid.NewGuid().ToString("N");

            List<string> assemblies = report.GetFiles()
                .Select(file => file.path)
                .Where(path => path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) && File.Exists(path))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            string targetPath = assemblies.FirstOrDefault(path =>
                string.Equals(Path.GetFileNameWithoutExtension(path), TargetAssembly, StringComparison.Ordinal));

            if (targetPath == null)
                throw new BuildFailedException($"Runtime jitter could not find {TargetAssembly}.dll in the player assemblies.");

            assemblies.Remove(targetPath);
            assemblies.Insert(0, targetPath);

            var rewriter = new JitterRewriter(seed);
            int rewrittenCount;
            // Prepare every output before replacing any input. A resolution failure must
            // not leave a mixture of renamed definitions and unchanged callers.
            var outputs = new Dictionary<string, byte[]>();
            using (var resolver = CreateResolver(assemblies))
                rewrittenCount = assemblies.Count(path => RewriteAssembly(path, rewriter, resolver, outputs));
            if (!outputs.ContainsKey(targetPath))
                throw new BuildFailedException("Runtime jitter found no eligible SDK definitions.");
            CommitOutputs(outputs);
            string mapPath = Environment.GetEnvironmentVariable("TINYSAUCE_JITTER_ASSET_MAP");
            if (!string.IsNullOrEmpty(mapPath))
                File.WriteAllText(mapPath, JsonUtility.ToJson(rewriter.AssetMap, true));
            SessionState.SetString(BuildStateKey, "complete");
            string seedPreview = seed.Substring(0, Math.Min(8, seed.Length));
            Debug.Log($"[RuntimeJitter] Rewrote {rewrittenCount} player assemblies with seed {seedPreview}…");
        }

        private static DefaultAssemblyResolver CreateResolver(IEnumerable<string> assemblies)
        {
            var resolver = new DefaultAssemblyResolver();
            // Use player compilation references, not the host process's framework.
            var references = CompilationPipeline.GetAssemblies(AssembliesType.Player)
                .SelectMany(assembly => assembly.compiledAssemblyReferences);
            foreach (string directory in assemblies.Concat(references)
                         .Select(Path.GetDirectoryName).Where(Directory.Exists).Distinct())
                resolver.AddSearchDirectory(directory);
            string netStandard = Path.Combine(EditorApplication.applicationContentsPath, "NetStandard", "ref", "2.1.0");
            if (Directory.Exists(netStandard))
                resolver.AddSearchDirectory(netStandard);
            return resolver;
        }

        private static bool RewriteAssembly(string path, JitterRewriter rewriter,
            IAssemblyResolver resolver, Dictionary<string, byte[]> outputs)
        {
            string pdbPath = Path.ChangeExtension(path, ".pdb");
            // Unity-generated symbols are Portable PDBs ("BSJB"). Precompiled
            // packages can instead ship Windows/native PDBs with the same file
            // extension. Feeding those to PortablePdbReaderProvider throws a
            // BadImageFormatException, so only preserve symbols we can read and
            // write on every editor platform.
            bool hasSymbols = IsPortablePdb(pdbPath);

            using (var peInput = new MemoryStream(File.ReadAllBytes(path), false))
            using (var pdbInput = hasSymbols ? new MemoryStream(File.ReadAllBytes(pdbPath), false) : null)
            {
                var readerParameters = new ReaderParameters
                {
                    ReadingMode = ReadingMode.Immediate,
                    AssemblyResolver = resolver,
                    ReadSymbols = hasSymbols,
                    SymbolStream = pdbInput,
                    SymbolReaderProvider = hasSymbols ? new PortablePdbReaderProvider() : null
                };

                AssemblyDefinition assembly;
                try
                {
                    assembly = AssemblyDefinition.ReadAssembly(peInput, readerParameters);
                }
                catch (BadImageFormatException)
                {
                    // BuildReport.GetFiles() also contains native plug-ins on
                    // some targets (notably Windows). They are not Cecil modules
                    // and cannot contain managed references that need rewriting.
                    return false;
                }

                using (assembly)
                {
                    if (!rewriter.Rewrite(assembly.MainModule))
                        return false;

                    using (var peOutput = new MemoryStream())
                    using (var pdbOutput = hasSymbols ? new MemoryStream() : null)
                    {
                        var writerParameters = new WriterParameters
                        {
                            WriteSymbols = hasSymbols,
                            SymbolStream = pdbOutput,
                            SymbolWriterProvider = hasSymbols ? new PortablePdbWriterProvider() : null
                        };

                        assembly.Write(peOutput, writerParameters);
                        outputs.Add(path, peOutput.ToArray());
                        if (hasSymbols)
                            outputs.Add(pdbPath, pdbOutput.ToArray());
                    }
                }
            }

            return true;
        }

        private static void CommitOutputs(Dictionary<string, byte[]> outputs)
        {
            foreach (var output in outputs)
                File.WriteAllBytes(output.Key, output.Value);

            // If a rewritten DLL had an unsupported PDB, do not leave that PDB
            // next to the new binary: its debug identity now describes the old
            // assembly and may confuse a later platform tool. These paths are
            // build outputs supplied by BuildReport, never source-package files.
            foreach (string dllPath in outputs.Keys.Where(path =>
                         path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)))
            {
                string pdbPath = Path.ChangeExtension(dllPath, ".pdb");
                if (!outputs.ContainsKey(pdbPath) && File.Exists(pdbPath))
                    File.Delete(pdbPath);
            }
        }

        private static bool IsPortablePdb(string path)
        {
            if (!File.Exists(path))
                return false;

            using (var stream = File.OpenRead(path))
            {
                // ECMA-335 metadata signature used by Portable PDB files.
                return stream.ReadByte() == 'B' &&
                       stream.ReadByte() == 'S' &&
                       stream.ReadByte() == 'J' &&
                       stream.ReadByte() == 'B';
            }
        }

        internal static bool IsDisabled()
        {
            string value = Environment.GetEnvironmentVariable(DisableEnvironmentVariable);
            return string.Equals(value, "1", StringComparison.Ordinal) ||
                   string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
        }

        private sealed class JitterRewriter
        {
            private readonly string _seed;
            private readonly HashSet<string> _namespaces = new HashSet<string>(OwnedNamespacePrefixes, StringComparer.Ordinal);
            private static readonly Regex OwnedTypeText = new Regex(
                @"(?<![\w.])(?:Voodoo\.Tiny\.Sauce|Voodoo\.Sauce|Voodoo\.Analytics|VoodooPackages\.TinySauce)(?:\.[\w`]+)+(?:[+/][\w`]+)*",
                RegexOptions.CultureInvariant);
            internal JitterRewriter(string seed)
            {
                _seed = seed;
            }

            [Serializable]
            internal sealed class SerializedTypeMap
            {
                public List<SerializedType> types = new List<SerializedType>();
            }
            [Serializable]
            internal sealed class SerializedType
            {
                public string original;
                public string renamed;
                public string assembly;
            }
            internal readonly SerializedTypeMap AssetMap = new SerializedTypeMap();

            internal bool Rewrite(ModuleDefinition module)
            {
                var typeDefinitions = GetAllTypes(module.Types)
                    .Select(type => new TypeRename(type, type.FullName, type.Namespace))
                    .Where(rename => ShouldRenameType(rename.OriginalFullName))
                    .ToList();

                bool ownsDefinitions = typeDefinitions.Count > 0;
                foreach (var definition in typeDefinitions)
                    if (!string.IsNullOrEmpty(definition.OriginalNamespace))
                        _namespaces.Add(definition.OriginalNamespace);
                bool hasTargetReference = module.AssemblyReferences.Any(reference =>
                    string.Equals(reference.Name, TargetAssembly, StringComparison.Ordinal));
                // Reflection-only callers need not have an assembly reference.
                bool textChanged = RewriteMonoScriptTables(module, typeDefinitions);
                textChanged |= RewriteReflectionStrings(module);
                if (!ownsDefinitions && !hasTargetReference)
                    return textChanged;

                RewriteMemberReferences(module);
                RewriteTypeReferences(module);
                if (ownsDefinitions)
                    RewriteDefinitions(typeDefinitions);
                foreach (var rename in typeDefinitions)
                    AssetMap.types.Add(new SerializedType {
                        original = rename.OriginalFullName.Replace('/', '+'),
                        renamed = rename.Type.FullName.Replace('/', '+'),
                        assembly = module.Assembly.Name.Name
                    });
                return true;
            }

            // Unity's MonoScript source generator stores a second copy of names in RVA
            // byte arrays. These are neither TypeReferences nor ldstr instructions.
            private bool RewriteMonoScriptTables(ModuleDefinition module, List<TypeRename> renames)
            {
                if (renames.Count == 0) return false;
                var names = renames.ToDictionary(
                    rename => Regex.Replace(rename.OriginalFullName.Replace('/', '.'), @"`\d+", ""),
                    rename => rename, StringComparer.Ordinal);
                bool changed = false;
                foreach (var type in module.Types.Where(type => type.Name == "UnitySourceGeneratedAssemblyMonoScriptTypes_v1"))
                foreach (var method in type.Methods.Where(method => method.HasBody))
                {
                    var instructions = method.Body.Instructions;
                    for (int index = 0; index < instructions.Count; index++)
                    {
                        var store = instructions[index];
                        if (store.OpCode != OpCodes.Stfld || !(store.Operand is FieldReference destination) ||
                            (destination.Name != "TypesData" && destination.Name != "FilePathsData")) continue;
                        // Recognize the generator's newarr/dup/ldtoken/InitializeArray/stfld sequence.
                        if (index < 5 || instructions[index - 1].OpCode != OpCodes.Call ||
                            !(instructions[index - 1].Operand is MethodReference initialize) ||
                            initialize.FullName != "System.Void System.Runtime.CompilerServices.RuntimeHelpers::InitializeArray(System.Array,System.RuntimeFieldHandle)" ||
                            instructions[index - 2].OpCode != OpCodes.Ldtoken ||
                            !(instructions[index - 2].Operand is FieldReference source) ||
                            instructions[index - 3].OpCode != OpCodes.Dup || instructions[index - 4].OpCode != OpCodes.Newarr ||
                            !(instructions[index - 4].Operand is TypeReference element) || element.FullName != "System.Byte" ||
                            instructions[index - 5].OpCode.FlowControl != FlowControl.Next ||
                            !instructions[index - 5].OpCode.Name.StartsWith("ldc.i4", StringComparison.Ordinal))
                            throw new BuildFailedException("Unsupported MonoScript table initializer: " + method.FullName);
                        var field = source.Resolve();
                        byte[] original = field.InitialValue;
                        byte[] rewritten = RewriteMonoScriptData(original, destination.Name == "TypesData", names);
                        if (original.SequenceEqual(rewritten)) continue;
                        // A compiler-generated size type can be shared by unrelated arrays.
                        // Give this field its own layout instead of resizing that shared type.
                        var layout = new TypeDefinition("", Alias("D", field.FullName),
                            TypeAttributes.NestedPrivate | TypeAttributes.ExplicitLayout | TypeAttributes.Sealed,
                            field.FieldType.Resolve().BaseType)
                        { ClassSize = rewritten.Length, PackingSize = 1 };
                        field.DeclaringType.NestedTypes.Add(layout);
                        field.FieldType = layout;
                        field.InitialValue = rewritten;
                        instructions[index - 2].Operand = field;
                        instructions[index - 5].OpCode = OpCodes.Ldc_I4;
                        instructions[index - 5].Operand = rewritten.Length;
                        changed = true;
                    }
                }
                return changed;
            }

            private byte[] RewriteMonoScriptData(byte[] data, bool types, Dictionary<string, TypeRename> names)
            {
                using (var output = new MemoryStream())
                {
                    int offset = 0;
                    while (offset < data.Length)
                    {
                        // Types: partial flag (1 byte). Paths: type count (4 bytes).
                        int prefix = types ? 1 : 4;
                        if (data.Length - offset < prefix + 4)
                            throw new BuildFailedException("Truncated MonoScript table.");
                        output.Write(data, offset, prefix);
                        offset += prefix;
                        int length = (data[offset] << 24) | (data[offset + 1] << 16) |
                                     (data[offset + 2] << 8) | data[offset + 3];
                        offset += 4;
                        if (length < 0 || length > data.Length - offset)
                            throw new BuildFailedException("Invalid MonoScript string length.");
                        string value = new UTF8Encoding(false, true).GetString(data, offset, length);
                        offset += length;
                        if (types)
                        {
                            int separator = value.IndexOf('|');
                            if (separator < 0) throw new BuildFailedException("Invalid MonoScript type entry.");
                            string fullName = value.Replace('|', '.').TrimStart('.');
                            if (names.TryGetValue(fullName, out var rename))
                            {
                                string rewritten = ReflectionTypeNameForDefinition(rename.OriginalFullName);
                                int leaf = rewritten.LastIndexOf('.');
                                value = leaf < 0 ? "|" + rewritten : rewritten.Substring(0, leaf) + "|" + rewritten.Substring(leaf + 1);
                            }
                            else if (ShouldRenameType(fullName))
                                throw new BuildFailedException("Unmapped SDK MonoScript type: " + fullName);
                        }
                        else if (IsSdkPath(value)) value = "src/" + Alias("S", value.Replace('\\', '/')) + ".cs";
                        byte[] bytes = Encoding.UTF8.GetBytes(value);
                        output.WriteByte((byte)(bytes.Length >> 24));
                        output.WriteByte((byte)(bytes.Length >> 16));
                        output.WriteByte((byte)(bytes.Length >> 8));
                        output.WriteByte((byte)bytes.Length);
                        output.Write(bytes, 0, bytes.Length);
                    }
                    return output.ToArray();
                }
            }

            private string ReflectionTypeNameForDefinition(string original)
            {
                int nested = original.LastIndexOf('/');
                if (nested >= 0)
                    return ReflectionTypeNameForDefinition(original.Substring(0, nested)) + "." + TypeName(original);
                int separator = original.LastIndexOf('.');
                string ns = separator < 0 ? (IsFacade(original) ? NamespaceName("global") : "")
                    : NamespaceName(original.Substring(0, separator));
                return (ns.Length == 0 ? "" : ns + ".") + TypeName(original);
            }

            private void RewriteDefinitions(List<TypeRename> renames)
            {
                foreach (TypeRename rename in renames)
                {
                    if (rename.OriginalFullName == "Voodoo.Tiny.Sauce.Internal.Analytics.AnalyticsManager")
                    {
                        foreach (ParameterDefinition parameter in rename.Type.Methods.SelectMany(method => method.Parameters)
                                     .Where(parameter => parameter.Name == "sauceSettings"))
                            parameter.Name = Alias("P", "parameter:" + rename.OriginalFullName + "::" + parameter.Name);
                    }
                    foreach (MethodDefinition method in rename.Type.Methods.Where(method => !method.IsConstructor && ShouldRenameMethod(rename.OriginalFullName, method.Name)))
                        method.Name = MethodName(rename.OriginalFullName, method.Name);
                    foreach (FieldDefinition field in rename.Type.Fields.Where(field => ShouldRenameField(rename.OriginalFullName, field.Name)))
                        field.Name = FieldName(rename.OriginalFullName, field.Name);
                    foreach (PropertyDefinition property in rename.Type.Properties.Where(property => ShouldRenameProperty(rename.OriginalFullName, property.Name)))
                        property.Name = PropertyName(rename.OriginalFullName, property.Name);
                    foreach (EventDefinition eventDefinition in rename.Type.Events.Where(_ => IsFacade(rename.OriginalFullName)))
                        eventDefinition.Name = EventName(rename.OriginalFullName, eventDefinition.Name);
                }

                foreach (TypeRename rename in renames.OrderByDescending(item => NestingDepth(item.OriginalFullName)))
                {
                    rename.Type.Name = TypeName(rename.OriginalFullName);
                    if (rename.Type.IsNested)
                        continue;

                    if (!string.IsNullOrEmpty(rename.OriginalNamespace))
                        rename.Type.Namespace = NamespaceName(rename.OriginalNamespace);
                    else if (IsFacade(rename.OriginalFullName))
                        rename.Type.Namespace = NamespaceName("global");
                }
            }

            private void RewriteMemberReferences(ModuleDefinition module)
            {
                foreach (MemberReference member in module.GetMemberReferences())
                {
                    string declaringType = member.DeclaringType?.FullName;
                    if (member is MethodReference method && !IsConstructor(method.Name) && ShouldRenameMethod(declaringType, method.Name))
                        method.Name = MethodName(declaringType, method.Name);
                    else if (member is FieldReference field && ShouldRenameField(declaringType, field.Name))
                        field.Name = FieldName(declaringType, field.Name);
                }
            }

            private void RewriteTypeReferences(ModuleDefinition module)
            {
                var references = module.GetTypeReferences()
                    .Select(type => new TypeReferenceRename(type, type.FullName, type.Namespace))
                    .Where(rename => ShouldRenameType(rename.OriginalFullName))
                    .OrderByDescending(rename => NestingDepth(rename.OriginalFullName))
                    .ToList();

                foreach (TypeReferenceRename rename in references)
                {
                    rename.Type.Name = TypeName(rename.OriginalFullName);
                    if (rename.Type.DeclaringType != null)
                        continue;

                    if (!string.IsNullOrEmpty(rename.OriginalNamespace))
                        rename.Type.Namespace = NamespaceName(rename.OriginalNamespace);
                    else if (IsFacade(rename.OriginalFullName))
                        rename.Type.Namespace = NamespaceName("global");
                }
            }

            private bool RewriteReflectionStrings(ModuleDefinition module)
            {
                bool changed = false;
                bool symbolsChanged = false;
                changed |= RewriteAttributes(module);
                changed |= RewriteAttributes(module.Assembly);
                foreach (TypeDefinition type in GetAllTypes(module.Types).ToList())
                {
                    changed |= RewriteAttributes(type);
                    foreach (var field in type.Fields) changed |= RewriteAttributes(field);
                    foreach (var property in type.Properties) changed |= RewriteAttributes(property);
                    foreach (var item in type.Events) changed |= RewriteAttributes(item);
                    foreach (FieldDefinition field in type.Fields.Where(field => field.HasConstant && field.Constant is string).ToList())
                    {
                        string original = (string)field.Constant;
                        string replacement = RewriteText(original);
                        if (HideLiteral(replacement))
                        {
                            // Compiled callers inline constants; reflection readers retain the
                            // original value through a runtime-initialized readonly field.
                            var decoder = StringDecoder(module);
                            field.Constant = null;
                            field.HasConstant = false;
                            field.IsLiteral = false;
                            field.IsStatic = true;
                            field.IsInitOnly = true;
                            var initializer = type.Methods.FirstOrDefault(m => m.Name == ".cctor");
                            if (initializer == null) {
                                initializer = new MethodDefinition(".cctor", MethodAttributes.Private | MethodAttributes.Static |
                                    MethodAttributes.SpecialName | MethodAttributes.RTSpecialName, module.TypeSystem.Void);
                                initializer.Body.Instructions.Add(Instruction.Create(OpCodes.Ret));
                                type.Methods.Add(initializer);
                            }
                            var il = initializer.Body.GetILProcessor();
                            var first = initializer.Body.Instructions[0];
                            il.InsertBefore(first, Instruction.Create(OpCodes.Ldstr, EncodeLiteral(replacement)));
                            il.InsertBefore(first, Instruction.Create(OpCodes.Call, decoder));
                            il.InsertBefore(first, Instruction.Create(OpCodes.Stsfld, field));
                            changed = true;
                        }
                        else if (replacement != original) { field.Constant = replacement; changed = true; }
                    }
                    foreach (MethodDefinition method in type.Methods)
                    {
                        changed |= RewriteAttributes(method);
                        changed |= RewriteAttributes(method.MethodReturnType);
                        foreach (var parameter in method.Parameters) changed |= RewriteAttributes(parameter);
                        if (!method.HasBody) continue;
                        foreach (var scope in method.DebugInformation.GetScopes())
                        for (var import = scope.Import; import != null; import = import.Parent)
                        foreach (var target in import.Targets)
                        {
                            if (target.Namespace != null && OwnedNamespacePrefixes.Any(prefix =>
                                target.Namespace == prefix || target.Namespace.StartsWith(prefix + ".", StringComparison.Ordinal)))
                            {
                                target.Namespace = NamespaceName(target.Namespace);
                                changed = true;
                            }
                        }
                        foreach (SequencePoint point in method.DebugInformation.SequencePoints)
                        {
                            Document document = point.Document;
                            if (document != null && IsSdkPath(document.Url))
                            {
                                document.Url = "src/" + Alias("S", document.Url.Replace('\\', '/')) + ".cs";
                                // Embedded source can contain original namespaces and paths.
                                document.EmbeddedSource = Array.Empty<byte>();
                                document.CustomDebugInformations.Clear();
                                changed = true;
                                symbolsChanged = true;
                            }
                        }
                        // Added decoder calls can push short branches beyond their range.
                        foreach (var branch in method.Body.Instructions)
                            if (branch.OpCode.OperandType == OperandType.ShortInlineBrTarget) {
                                string longName = branch.OpCode.Name.Substring(0, branch.OpCode.Name.Length - 2);
                                branch.OpCode = typeof(OpCodes).GetFields().Where(f => f.FieldType == typeof(OpCode))
                                    .Select(f => (OpCode)f.GetValue(null)).Single(code => code.Name == longName);
                            }
                        foreach (Instruction instruction in method.Body.Instructions.ToList())
                        {
                            if (instruction.OpCode != OpCodes.Ldstr || !(instruction.Operand is string value))
                                continue;
                            string replacement = IsAssemblyNameArgument(instruction)
                                ? RewriteAssemblyName(value) : RewriteText(value);
                            if (HideLiteral(replacement)) {
                                instruction.Operand = EncodeLiteral(replacement);
                                method.Body.GetILProcessor().InsertAfter(instruction, Instruction.Create(OpCodes.Call, StringDecoder(module)));
                                changed = true;
                            }
                            else if (replacement != value) { instruction.Operand = replacement; changed = true; }
                        }
                    }
                }
                // SourceLink maps document paths back to the original checkout.
                if (symbolsChanged)
                    for (int i = module.CustomDebugInformations.Count - 1; i >= 0; i--)
                        if (module.CustomDebugInformations[i] is SourceLinkDebugInformation)
                            module.CustomDebugInformations.RemoveAt(i);
                return changed;
            }

            private static bool HideLiteral(string value) => value != null &&
                (value.IndexOf("voodoo", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 value.IndexOf("tinysauce", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 Regex.IsMatch(value, @"TSDebug[A-Za-z0-9_]*|TSEventSystem(?:New)?|TSSceneLoader|TSVersion", RegexOptions.IgnoreCase));

            private int LiteralKey => 1 + (int)(_seed.Aggregate(0u, (hash, c) => hash * 31 + c) % 255);
            private string EncodeLiteral(string value) => Convert.ToBase64String(
                Encoding.UTF8.GetBytes(value).Select(b => (byte)(b ^ LiteralKey)).ToArray());

            private MethodDefinition StringDecoder(ModuleDefinition module)
            {
                string name = Alias("D", "literal-decoder");
                var existing = module.Types.FirstOrDefault(t => t.Name == name);
                if (existing != null) return existing.Methods[0];
                var helper = new TypeDefinition("", name, TypeAttributes.NotPublic | TypeAttributes.Abstract | TypeAttributes.Sealed,
                    module.TypeSystem.Object);
                module.Types.Add(helper);
                var decode = new MethodDefinition("Decode", MethodAttributes.Assembly | MethodAttributes.Static, module.TypeSystem.String);
                decode.Parameters.Add(new ParameterDefinition(module.TypeSystem.String));
                helper.Methods.Add(decode);
                var bytes = new ArrayType(module.TypeSystem.Byte);
                var convert = new TypeReference("System", "Convert", module, module.TypeSystem.CoreLibrary);
                var encoding = new TypeReference("System.Text", "Encoding", module, module.TypeSystem.CoreLibrary);
                var fromBase64 = new MethodReference("FromBase64String", bytes, convert) { HasThis = false };
                fromBase64.Parameters.Add(new ParameterDefinition(module.TypeSystem.String));
                var utf8 = new MethodReference("get_UTF8", encoding, encoding) { HasThis = false };
                var getString = new MethodReference("GetString", module.TypeSystem.String, encoding) { HasThis = true };
                getString.Parameters.Add(new ParameterDefinition(bytes));
                decode.Body.InitLocals = true;
                decode.Body.Variables.Add(new VariableDefinition(bytes));
                decode.Body.Variables.Add(new VariableDefinition(module.TypeSystem.Int32));
                var il = decode.Body.GetILProcessor();
                var loop = Instruction.Create(OpCodes.Ldloc_0);
                var check = Instruction.Create(OpCodes.Ldloc_1);
                il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Call, fromBase64); il.Emit(OpCodes.Stloc_0);
                il.Emit(OpCodes.Ldc_I4_0); il.Emit(OpCodes.Stloc_1); il.Emit(OpCodes.Br, check);
                il.Append(loop); il.Emit(OpCodes.Ldloc_1); il.Emit(OpCodes.Ldloc_0); il.Emit(OpCodes.Ldloc_1);
                il.Emit(OpCodes.Ldelem_U1); il.Emit(OpCodes.Ldc_I4, LiteralKey); il.Emit(OpCodes.Xor); il.Emit(OpCodes.Conv_U1);
                il.Emit(OpCodes.Stelem_I1); il.Emit(OpCodes.Ldloc_1); il.Emit(OpCodes.Ldc_I4_1); il.Emit(OpCodes.Add); il.Emit(OpCodes.Stloc_1);
                il.Append(check); il.Emit(OpCodes.Ldloc_0); il.Emit(OpCodes.Ldlen); il.Emit(OpCodes.Conv_I4); il.Emit(OpCodes.Blt, loop);
                il.Emit(OpCodes.Call, utf8); il.Emit(OpCodes.Ldloc_0); il.Emit(OpCodes.Callvirt, getString); il.Emit(OpCodes.Ret);
                return decode;
            }

            private bool RewriteAttributes(ICustomAttributeProvider provider)
            {
                bool changed = false;
                foreach (var attribute in provider.CustomAttributes.ToList())
                {
                    string attributeName = attribute.AttributeType.FullName;
                    bool branded = attribute.ConstructorArguments.Any(BrandedArgument) ||
                        attribute.Fields.Any(a => BrandedArgument(a.Argument)) ||
                        attribute.Properties.Any(a => BrandedArgument(a.Argument));
                    // Editor presentation metadata is unnecessary in player DLLs.
                    if (branded && (attributeName == "UnityEngine.HeaderAttribute" ||
                        attributeName == "UnityEngine.TooltipAttribute" ||
                        attributeName == "UnityEngine.CreateAssetMenuAttribute" ||
                        attributeName == "UnityEngine.AddComponentMenu")) {
                        provider.CustomAttributes.Remove(attribute);
                        changed = true;
                        continue;
                    }
                    if (attributeName == "System.Runtime.CompilerServices.InternalsVisibleToAttribute" &&
                        attribute.ConstructorArguments.Count == 1 &&
                        attribute.ConstructorArguments[0].Value is string friend &&
                        friend.Split(',')[0].Trim() == "TinySauce.Editor") {
                        provider.CustomAttributes.Remove(attribute);
                        changed = true;
                        continue;
                    }
                    for (int i = 0; i < attribute.ConstructorArguments.Count; i++)
                        {
                            var argument = RewriteArgument(attribute.ConstructorArguments[i], ref changed);
                            if (attributeName == "System.ObsoleteAttribute" && argument.Value is string message && HideLiteral(message)) {
                                argument = new CustomAttributeArgument(argument.Type,
                                    Regex.Replace(message, "TinySauce|Voodoo", "SDK", RegexOptions.IgnoreCase));
                                changed = true;
                            }
                            attribute.ConstructorArguments[i] = argument;
                        }
                    for (int i = 0; i < attribute.Fields.Count; i++)
                    {
                        var argument = attribute.Fields[i];
                        attribute.Fields[i] = new CustomAttributeNamedArgument(argument.Name, RewriteArgument(argument.Argument, ref changed));
                    }
                    for (int i = 0; i < attribute.Properties.Count; i++)
                    {
                        var argument = attribute.Properties[i];
                        attribute.Properties[i] = new CustomAttributeNamedArgument(argument.Name, RewriteArgument(argument.Argument, ref changed));
                    }
                }
                return changed;
            }

            private static bool BrandedArgument(CustomAttributeArgument argument)
            {
                if (argument.Value is string text) return HideLiteral(text);
                if (argument.Value is CustomAttributeArgument[] array) return array.Any(BrandedArgument);
                if (argument.Value is CustomAttributeArgument boxed) return BrandedArgument(boxed);
                return false;
            }

            private CustomAttributeArgument RewriteArgument(CustomAttributeArgument argument, ref bool changed)
            {
                if (argument.Value is string value)
                {
                    string replacement = RewriteText(value);
                    changed |= replacement != value;
                    return new CustomAttributeArgument(argument.Type, replacement);
                }
                if (argument.Value is CustomAttributeArgument[] array)
                    for (int i = 0; i < array.Length; i++) array[i] = RewriteArgument(array[i], ref changed);
                if (argument.Value is CustomAttributeArgument boxed)
                    return new CustomAttributeArgument(argument.Type, RewriteArgument(boxed, ref changed));
                return argument;
            }

            private static bool IsSdkPath(string value) => value != null &&
                value.Replace('\\', '/').IndexOf("Assets/VoodooPackages/TinySauce/", StringComparison.OrdinalIgnoreCase) >= 0;

            private static bool IsAssemblyNameArgument(Instruction instruction)
            {
                var next = instruction.Next;
                while (next != null && next.OpCode == OpCodes.Nop) next = next.Next;
                if (!(next?.Operand is MethodReference method)) return false;
                return (method.DeclaringType.FullName == "System.Reflection.Assembly" &&
                        (method.Name == "Load" || method.Name == "LoadFrom" || method.Name == "LoadFile")) ||
                       (method.DeclaringType.FullName == "System.Reflection.AssemblyName" && method.Name == ".ctor");
            }

            private static string RewriteAssemblyName(string value)
            {
                if (TargetAssembly == OriginalFacade) return value;
                if (value == OriginalFacade + ".dll") return TargetAssembly + ".dll";
                if (value == OriginalFacade || value.StartsWith(OriginalFacade + ",", StringComparison.Ordinal))
                    return TargetAssembly + value.Substring(OriginalFacade.Length);
                return value;
            }

            private string RewriteText(string value)
            {
                // This SDK component is in the global namespace, outside the
                // namespace-prefix matcher. Preserve reflection and nested names.
                value = Regex.Replace(value, @"(?<![\w.])TSSceneLoader(?:[+][\w`]+)*(?![\w])",
                    match => ReflectionTypeName(match.Value));
                if (value == OriginalFacade)
                    return NamespaceName("global") + "." + TypeName(OriginalFacade);
                // These are source/build paths, not Resources.Load keys. Keep URLs
                // untouched; neither matcher targets endpoint hostnames.
                if (IsSdkPath(value))
                    return "src/" + Alias("S", value.Replace('\\', '/'));
                if (_namespaces.Contains(value)) return NamespaceName(value);
                if (TargetAssembly != OriginalFacade)
                {
                    // Assembly-qualified reflection names, including generic arguments.
                    value = Regex.Replace(value, @"(?<=,)(\s*)TinySauce(?=\s*(?:,|\]|$))",
                        match => match.Groups[1].Value + TargetAssembly);
                }
                value = Regex.Replace(value, @"(?<![\w.])TinySauce(?=,\s*" + Regex.Escape(TargetAssembly) + @"(?:,|\]|$))",
                    match => NamespaceName("global") + "." + TypeName(OriginalFacade));
                return OwnedTypeText.Replace(value, match => _namespaces.Contains(match.Value)
                    ? NamespaceName(match.Value) : ReflectionTypeName(match.Value));
            }

            private string ReflectionTypeName(string value)
            {
                string cecilName = value.Replace('+', '/');
                int nested = cecilName.LastIndexOf('/');
                if (nested >= 0)
                    return ReflectionTypeName(cecilName.Substring(0, nested)) + "+" + TypeName(cecilName);
                int separator = cecilName.LastIndexOf('.');
                if (separator < 0) return TypeName(cecilName);
                return NamespaceName(cecilName.Substring(0, separator)) + "." + TypeName(cecilName);
            }

            private string NamespaceName(string original) => Alias("N", "namespace:" + original);
            private string TypeName(string original)
            {
                string leaf = original.Substring(original.LastIndexOf('/') + 1);
                int arity = leaf.LastIndexOf('`');
                return Alias("C", "type:" + original) + (arity < 0 ? "" : leaf.Substring(arity));
            }
            private string MethodName(string type, string original) => Alias("M", "method:" + type + "::" + original);
            private string FieldName(string type, string original) => Alias("F", "field:" + type + "::" + original);
            private string PropertyName(string type, string original) => Alias("P", "property:" + type + "::" + original);
            private string EventName(string type, string original) => Alias("E", "event:" + type + "::" + original);

            private string Alias(string prefix, string identity)
            {
                ulong hash = 14695981039346656037UL;
                string input = _seed + "|" + identity;
                foreach (char character in input)
                {
                    hash ^= character;
                    hash *= 1099511628211UL;
                }

                const string alphabet = "abcdefghijklmnopqrstuvwxyz234567";
                var characters = new char[12];
                for (int index = 0; index < characters.Length; index++)
                {
                    characters[index] = alphabet[(int)(hash & 31)];
                    hash = (hash >> 5) ^ (hash << 3);
                }
                return prefix + new string(characters);
            }

            private static bool ShouldRenameType(string fullName)
            {
                if (string.IsNullOrEmpty(fullName))
                    return false;
                if (fullName.Equals("TSSceneLoader", StringComparison.Ordinal) ||
                    fullName.Equals(OriginalFacade, StringComparison.Ordinal) ||
                    fullName.StartsWith(OriginalFacade + "/", StringComparison.Ordinal) ||
                    OwnedNamespacePrefixes.Any(prefix =>
                        fullName.StartsWith(prefix + ".", StringComparison.Ordinal) ||
                        fullName.StartsWith(prefix + "/", StringComparison.Ordinal)))
                    return true;

                int nested = fullName.LastIndexOf('/');
                if (nested >= 0 && ShouldRenameType(fullName.Substring(0, nested)))
                    return true;

                string leafName = fullName.Substring(fullName.LastIndexOfAny(new[] { '.', '/' }) + 1);
                return leafName.StartsWith(OriginalFacade, StringComparison.Ordinal);
            }

            // Keep this allowlist scoped to declaring types: Unity callbacks, serialized
            // fields, interface contracts and unrelated SDK members retain their names.
            private const string BehaviourType = "Voodoo.Tiny.Sauce.Internal.TinySauceBehaviour";
            private static bool ShouldRenameMethod(string type, string name) => IsFacade(type) ||
                (type == BehaviourType && (name == "get_sauceSettings" || name == "set_sauceSettings" ||
                    name == "InitTracking" || name == "AdTrackingInit" || name == "Old__AdTrackingInit")) ||
                (type == "Voodoo.Tiny.Sauce.Internal.Analytics.GameAnalyticsWrapper" && name == "InstantiateGameAnalytics") ||
                // Lambda/local-function methods can repeat the enclosing method name.
                (type != null && (type == BehaviourType || type.StartsWith(BehaviourType + "/", StringComparison.Ordinal)) &&
                    (name.StartsWith("<InitTracking>", StringComparison.Ordinal) ||
                     name.StartsWith("<AdTrackingInit>", StringComparison.Ordinal) ||
                     name.StartsWith("<Old__AdTrackingInit>", StringComparison.Ordinal)));

            private static bool ShouldRenameField(string type, string name) => IsFacade(type) ||
                (type == BehaviourType && name == "<sauceSettings>k__BackingField") ||
                (type == "Voodoo.Tiny.Sauce.Privacy.PrivacyScreenBehaviour" && name == "_sauceSettings");

            private static bool ShouldRenameProperty(string type, string name) => IsFacade(type) ||
                (type == BehaviourType && name == "sauceSettings");

            private static bool IsFacade(string name) => string.Equals(name, OriginalFacade, StringComparison.Ordinal);
            private static bool IsConstructor(string name) => name == ".ctor" || name == ".cctor";
            private static int NestingDepth(string name) => string.IsNullOrEmpty(name) ? 0 : name.Count(c => c == '/');

            private static IEnumerable<TypeDefinition> GetAllTypes(IEnumerable<TypeDefinition> roots)
            {
                foreach (TypeDefinition type in roots)
                {
                    yield return type;
                    foreach (TypeDefinition nested in GetAllTypes(type.NestedTypes))
                        yield return nested;
                }
            }

            private sealed class TypeRename
            {
                internal readonly TypeDefinition Type;
                internal readonly string OriginalFullName;
                internal readonly string OriginalNamespace;
                internal TypeRename(TypeDefinition type, string fullName, string originalNamespace)
                {
                    Type = type;
                    OriginalFullName = fullName;
                    OriginalNamespace = originalNamespace;
                }
            }

            private sealed class TypeReferenceRename
            {
                internal readonly TypeReference Type;
                internal readonly string OriginalFullName;
                internal readonly string OriginalNamespace;
                internal TypeReferenceRename(TypeReference type, string fullName, string originalNamespace)
                {
                    Type = type;
                    OriginalFullName = fullName;
                    OriginalNamespace = originalNamespace;
                }
            }
        }
    }
}

#if UNITY_ANDROID
namespace Voodoo.Runtime.Jitter
{
    // Unity can log and swallow script-DLL callback exceptions. Check again in
    // the Android pipeline before Gradle is allowed to package the application.
    internal sealed class TinySauceJitterAndroidBuildGate : UnityEditor.Android.IPostGenerateGradleAndroidProject
    {
        public int callbackOrder => int.MaxValue;
        public void OnPostGenerateGradleAndroidProject(string path)
        {
            TinySauceJitterPostProcessor.RequireSuccessfulRewrite();
            if (!TinySauceJitterPostProcessor.IsDisabled())
                TinySauceJitterPostProcessor.RewriteSerializedAssets(path, "android");
        }
    }
}
#endif
