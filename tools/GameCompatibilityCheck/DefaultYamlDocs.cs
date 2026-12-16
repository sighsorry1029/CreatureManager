using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text;
using Mono.Cecil;
using MonoMod.Utils;

// Export/check first-launch templates from the compiled plugin, without initializing
// Unity-dependent manager classes. No user/game configuration is read or rewritten.
internal static class DefaultYamlDocs
{
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly Dictionary<MethodInfo, MethodInfo> Copies = new();

    internal static void Run(Assembly plugin)
    {
        string? directory = Environment.GetEnvironmentVariable("CREATUREMANAGER_DEFAULT_YAML_DIR");
        if (string.IsNullOrWhiteSpace(directory)) return;
        directory = Path.GetFullPath(directory);
        bool write = Environment.GetEnvironmentVariable("CREATUREMANAGER_WRITE_DEFAULT_YAML") == "1";
        var templates = new[]
        {
            ("levels.yml", "CreatureDomainManager", "BuildDefaultLevelOverrideYaml"),
            ("modifier.yml", "CreatureDomainManager", "BuildValidatedModifierDefaults"),
            ("karma.yml", "CreatureKarmaManager", "BuildDefaultYaml"),
            ("factions.yml", "CreatureFactionManager", "BuildDefaultOverrideYaml"),
            ("creatures.yml", "CreatureDomainManager", "BuildDefaultOverrideYaml"),
            ("ai.yml", "CreatureDomainManager", "BuildDefaultAiOverrideYaml"),
            ("attacks.yml", "CreatureDomainManager", "BuildDefaultAttackOverrideYaml"),
            ("projectile.yml", "CreatureDomainManager", "BuildDefaultProjectileOverrideYaml")
        };
        var generated = new Dictionary<string, string>();
        Type yamlStream = plugin.GetType("YamlDotNet.RepresentationModel.YamlStream", true)!;
        foreach (var template in templates)
        {
            Type owner = plugin.GetType("CreatureManager." + template.Item2, true)!;
            string yaml = (string)Copy(owner.GetMethod(template.Item3, Static)!).Invoke(null, Array.Empty<object>())!;
            // Validate every output before writing any documentation file.
            using var reader = new StringReader(yaml);
            yamlStream.GetMethod("Load", new[] { typeof(TextReader) })!.Invoke(Activator.CreateInstance(yamlStream), new object[] { reader });
            generated.Add(template.Item1, Normalize(yaml));
        }

        CheckModifierFileCreation(plugin, generated["modifier.yml"]);
        CheckAttackReferences(plugin);
        CheckReferenceCommands(plugin);
        if (write) Directory.CreateDirectory(directory);
        foreach (var file in generated)
        {
            string path = Path.Combine(directory, file.Key);
            bool matches = File.Exists(path) && Normalize(File.ReadAllText(path)) == file.Value;
            if (matches) continue;
            if (!write) throw new InvalidOperationException("Default YAML documentation is missing or stale: " + path);
            File.WriteAllText(path, file.Value, new UTF8Encoding(false));
        }
        System.Console.WriteLine($"Default YAML documentation: {generated.Count} templates parsed and {(write ? "exported" : "matched")} at {directory}. No Unity scene or user configuration was used.");
    }

    private static string Normalize(string yaml) => yaml.Replace("\r\n", "\n");

    private static void CheckAttackReferences(Assembly plugin)
    {
        const BindingFlags instance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        Type type = plugin.GetType("CreatureManager.CreaturePrefabRegistry+AttackUsage", true)!;
        object usage = Activator.CreateInstance(type, true)!;
        void Add(string creature, string attack) =>
            type.GetMethod("Add", instance)!.Invoke(usage, new object[] { creature, attack });
        string? List(string method, string key)
        {
            object? names = type.GetMethod(method, instance)!.Invoke(usage, new object[] { key });
            return names == null ? null : (string)plugin.GetType("CreatureManager.CreatureReferenceWriter", true)!
                .GetMethod("FormatInlineList", Static)!.Invoke(null, new[] { names })!;
        }

        Add("Troll_sleeping", "swing");
        Add("Troll_sleeping", "swing");
        Add("TROLL_SLEEPING", "SWING");
        if (List("SharedUsersOf", "swing") != null || List("AttacksFor", "Boar") != null)
            throw new InvalidOperationException("Repeated slots or empty loadouts must not add reference links.");
        Add("Troll", "swing");
        Add("Troll", "hit:heavy");
        if (List("SharedUsersOf", "swing") != "[Troll, Troll_sleeping]" ||
            List("AttacksFor", "Troll") != "['hit:heavy', swing]")
            throw new InvalidOperationException("Missing or misquoted creature/attack links.");
        Add("Another", "swing");
        if (List("SharedUsersOf", "swing") != "[Another, Troll, Troll_sleeping]")
            throw new InvalidOperationException("Three or more shared users must remain visible.");

        Type manager = plugin.GetType("CreatureManager.CreatureDomainManager", true)!;
        Type snapshotType = manager.GetNestedType("DefinitionSnapshot", BindingFlags.NonPublic)!;
        object snapshot = FormatterServices.GetUninitializedObject(snapshotType);
        var metadata = new List<(object Entry, PropertyInfo Property)>();
        foreach (var (field, property) in new[] { ("Creatures", "AttackPrefabs"), ("Attacks", "UsedByCreatures"), ("Projectiles", "UsedByAttacks") })
        {
            FieldInfo list = snapshotType.GetField(field, instance)!;
            var definitions = (System.Collections.IList)Activator.CreateInstance(list.FieldType)!;
            Type definition = list.FieldType.GetGenericArguments()[0];
            object entry = Activator.CreateInstance(definition)!;
            PropertyInfo link = definition.GetProperty(property)!;
            link.SetValue(entry, new List<string> { "ref_only" });
            metadata.Add((entry, link));
            definitions.Add(entry);
            list.SetValue(snapshot, definitions);
        }
        Copy(manager.GetMethod("StripReferenceMetadata", Static)!).Invoke(null, new[] { snapshot });
        foreach (var (entry, property) in metadata)
            if (property.GetValue(entry) != null)
                throw new InvalidOperationException("Reference metadata survived stripping: " + property.Name);
        System.Console.WriteLine("Creature attack links: distinct users, lookup direction, quoting and metadata removal passed.");
    }

    private static void CheckReferenceCommands(Assembly plugin)
    {
        Type manager = plugin.GetType("CreatureManager.CreatureDomainManager", true)!;
        Type snapshotType = manager.GetNestedType("ReferenceFileSnapshot", BindingFlags.NonPublic)!;
        string[] scopes = { "creature", "ai", "attack", "loadout", "projectile", "texture" };
        object snapshot = snapshotType.GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic).Single()
            .Invoke(scopes.Concat(new[] { "signature" }).ToArray());

        // Supply the scene snapshot as a parameter and capture the output in memory.
        // No game databases or live prefabs are available to rebuild from here.
        using var command = new DynamicMethodDefinition(manager.GetMethod("TryWriteReferenceConfigurationFile", Static)!);
        typeof(DynamicMethodDefinition).GetProperty(nameof(DynamicMethodDefinition.OriginalMethod))!.SetValue(command, null);
        command.OwnerType = typeof(DefaultYamlDocs);
        var input = new ParameterDefinition(command.Module.ImportReference(snapshotType));
        command.Definition.Parameters.Add(input);
        var instructions = command.Definition.Body.Instructions;
        var load = instructions.Single(i => i.Operand is FieldReference { Name: "CapturedReferenceFiles" });
        load.OpCode = Mono.Cecil.Cil.OpCodes.Ldarg;
        load.Operand = input;
        foreach (var op in instructions)
        {
            if (op.Operand is not MethodReference method || method.DeclaringType.FullName != manager.FullName) continue;
            if (method.Name == "TryWriteGeneratedFile")
                op.Operand = command.Module.ImportReference(typeof(DefaultYamlDocs).GetMethod(nameof(CaptureOutput), Static)!);
            else if (method.Name.StartsWith("get_", StringComparison.Ordinal))
                op.Operand = command.Module.ImportReference(Copy((MethodInfo)method.ResolveReflection()));
        }
        MethodInfo write = command.Generate();
        foreach (string scope in scopes)
        {
            object?[] args = { scope, null, null, snapshot };
            if (!(bool)write.Invoke(null, args)! || !Equals(args[2], scope))
                throw new InvalidOperationException("Wrong pre-override output for " + scope);
            args[3] = null;
            if ((bool)write.Invoke(null, args)! || string.IsNullOrEmpty(args[2] as string))
                throw new InvalidOperationException("Missing reference snapshot did not block " + scope);
        }
        System.Console.WriteLine("Manual reference snapshot: six original outputs and missing snapshot protection passed.");
    }

    private static bool CaptureOutput(string path, Func<string> content, string label, out string result)
    {
        result = content();
        return true;
    }

    private static void CheckModifierFileCreation(Assembly plugin, string freshTemplate)
    {
        MethodInfo install = plugin.GetType("CreatureManager.CreatureModifierDefaults", true)!.GetMethod("Install", Static)!;
        Func<string> defaults = () => freshTemplate;
        string directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "CM-modifiers-" + Guid.NewGuid())).FullName;
        string path = Path.Combine(directory, "modifier.yml");
        string marker = Path.Combine(directory, "modifier-defaults-version.txt");
        string? Install(Func<string>? template = null)
        {
            object?[] args = { path, template ?? defaults, null };
            install.Invoke(null, args);
            return (string?)args[2];
        }
        void Require(bool test, string message)
        {
            if (!test) throw new InvalidOperationException("Modifier defaults v2: " + message);
        }
        string[] Backups() => Directory.GetFiles(directory, "*.yml.bak");
        const string stamp = "20261212-120000-0000000";
        string pendingBackup = Path.Combine(directory, $"modifier.v1.{stamp}.yml.bak");
        byte[] user = { 0xff, 0xfe, 35, 0, 72, 0, 13, 0, 10, 0 };
        try
        {
            string original = Path.Combine(directory, "levels.yml");
            File.WriteAllText(original, "Troll: {modifiers: []}");
            Require(Install() == null && File.ReadAllText(path) == freshTemplate && File.ReadAllText(marker) == "2" &&
                    Backups().Length == 0, "fresh install");
            foreach (byte[] legacy in new[] { Array.Empty<byte>(), Encoding.UTF8.GetBytes("# disabled"),
                         Encoding.UTF8.GetBytes("Troll: {modifiers: []}"), user })
            {
                File.Delete(marker);
                File.WriteAllBytes(path, legacy);
                string? backup = Install();
                Require(backup != null && File.ReadAllBytes(backup).SequenceEqual(legacy) &&
                        File.ReadAllText(path) == freshTemplate && File.ReadAllText(marker) == "2", "byte-exact legacy backup");
                File.Delete(backup!);
                File.WriteAllBytes(path, user);
                Require(Install() == null && File.ReadAllBytes(path).SequenceEqual(user) && Backups().Length == 0,
                    "completion survives edits and moving the backup");
            }
            File.Delete(path);
            Require(Install() == null && File.ReadAllText(path) == freshTemplate, "deleted active file recreated");
            File.WriteAllBytes(path, user);
            File.WriteAllText(marker, "1");
            using (new FileStream(Path.Combine(directory, "cache", "modifier-defaults.lock"), FileMode.Open,
                       FileAccess.ReadWrite, FileShare.None))
            {
                try { Install(); throw new Exception("concurrent migration acquired the lock"); }
                catch (TargetInvocationException ex) when (ex.InnerException is IOException) { }
                Require(File.ReadAllText(marker) == "1" && File.ReadAllBytes(path).SequenceEqual(user) && Backups().Length == 0,
                        "busy lock leaves pending work to the owner");
            }
            try { Install(() => throw new InvalidDataException("test invalid template")); throw new Exception("accepted invalid defaults"); }
            catch (TargetInvocationException ex) when (ex.InnerException is InvalidDataException) { }
            Require(File.ReadAllBytes(path).SequenceEqual(user) && File.ReadAllText(marker).StartsWith("pending-v2 ") &&
                    Backups().Length == 0, "interruption before swap preserves the original");
            string retryBackup = Install()!;
            Require(File.ReadAllBytes(retryBackup).SequenceEqual(user) && File.ReadAllText(marker) == "2", "retry completes");
            File.Move(retryBackup, pendingBackup);
            File.WriteAllText(marker, "pending-v2 " + stamp);
            File.WriteAllText(path, "edited after replacement");
            Require(Install() == pendingBackup && Backups().Length == 1 && File.ReadAllText(path) == "edited after replacement" &&
                    File.ReadAllText(marker) == "2", "interruption after swap preserves later edits");
            File.WriteAllText(marker, "pending-v2 " + stamp);
            File.Delete(path);
            Require(Install() == pendingBackup && File.ReadAllText(path) == freshTemplate && File.ReadAllBytes(pendingBackup).SequenceEqual(user),
                    "missing active file after replacement retains the backup");
            File.WriteAllText(path, "fresh edit");
            File.WriteAllText(marker, "pending-v2 new");
            Require(Install() == null && File.ReadAllText(path) == "fresh edit" && Backups().Length == 1,
                    "fresh installation interrupted after creation");
            File.WriteAllText(marker, "3");
            Require(Install() == null && File.ReadAllText(marker) == "3" && File.ReadAllText(path) == "fresh edit",
                    "future defaults version");
            File.WriteAllText(marker, "pending-v2 ../levels.yml");
            try { Install(); throw new Exception("accepted malformed marker"); }
            catch (TargetInvocationException ex) when (ex.InnerException is InvalidDataException) { }
            Require(File.ReadAllText(original) == "Troll: {modifiers: []}" && File.ReadAllText(path) == "fresh edit",
                    "unknown marker preserves data");
            CheckModifierInstallRole(plugin);
            System.Console.WriteLine("Modifier defaults v2: local world selection, fresh install, byte-exact backups, retries, edits and future versions passed.");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static int selectedWorlds;
    private static void SelectedWorld() => selectedWorlds++;

    private static void CheckModifierInstallRole(Assembly plugin)
    {
        MethodInfo postfix = plugin.GetType("CreatureManager.CreatureManagerLocalModifierDefaultsPatch", true)!.GetMethod("Postfix", Static)!;
        using var body = new DynamicMethodDefinition(postfix);
        body.Definition.Body.Instructions.Single(i => i.Operand is MethodReference { Name: "PrepareLocalWorldModifiers" })
            .Operand = body.Module.ImportReference(typeof(DefaultYamlDocs).GetMethod(nameof(SelectedWorld), Static)!);
        MethodInfo hook = body.Generate();
        var world = (World)FormatterServices.GetUninitializedObject(typeof(World));
        selectedWorlds = 0;
        foreach (bool server in new[] { false, true })
        foreach (World? selected in new World?[] { null, world })
        foreach (bool ran in new[] { false, true })
        {
            int before = selectedWorlds;
            hook.Invoke(null, new object?[] { server, selected, ran });
            if (selectedWorlds != before + (ran && server && selected != null ? 1 : 0))
                throw new InvalidOperationException("Unexpected local modifier defaults migration for role.");
        }
    }

    private static MethodInfo Copy(MethodInfo source)
    {
        if (Copies.TryGetValue(source, out MethodInfo existing)) return existing;
        using var copy = new DynamicMethodDefinition(source);
        typeof(DynamicMethodDefinition).GetProperty(nameof(DynamicMethodDefinition.OriginalMethod))!.SetValue(copy, null);
        copy.OwnerType = typeof(DefaultYamlDocs);
        foreach (var instruction in copy.Definition.Body.Instructions)
        {
            if (!(instruction.Operand is MethodReference called) || called.DeclaringType.FullName != source.DeclaringType!.FullName) continue;
            var method = (MethodInfo)called.ResolveReflection();
            if (!method.IsStatic) continue;
            // The preset method's invalid-value fallback is recursive. Generated templates
            // enumerate only valid presets; keep the original unreachable fallback call.
            if (method == source) continue;
            instruction.Operand = copy.Module.ImportReference(Copy(method));
        }
        return Copies[source] = copy.Generate();
    }
}
