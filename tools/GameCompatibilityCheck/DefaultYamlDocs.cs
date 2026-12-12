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
