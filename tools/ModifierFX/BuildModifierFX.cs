using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CreatureManager;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

// Run only in the isolated project created by Build.ps1. Output contains no scripts.
public static class BuildModifierFX
{
    private const string Dir = "Assets/Effects/";
    private const string Bundle = "cm_modifier_fx";
    private static Material solid, dust, fog, cloud;
    private static Mesh edge, spiral, grave, flames, shards, motes;
    private static readonly Mesh[] Runes = new Mesh[4];
    private static readonly string[] Stages = { "voidcaller_channel", "voidcaller_departure",
        "voidcaller_arrival", "voidcaller_cancel", "necromancer_channel", "necromancer_raise",
        "blink_departure", "blink_arrival", "vortex", "reflection", "reaping", "deathward", "vampiric" };

    public static void Run()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Effects")) AssetDatabase.CreateFolder("Assets", "Effects");
        solid = MaterialFor("Stone", null);
        dust = MaterialFor("Splinter", Shape(false));
        fog = MaterialFor("Vapour", Shape(true));
        cloud = MaterialFor("CloudBillboard", Cloud());
        edge = Geometry("Boundary", s => s.Boundary());
        spiral = Geometry("Whorl", s => s.Swirl());
        grave = Geometry("GraveSeal", s => s.GraveSeal());
        flames = Geometry("SoulFlames", s => s.SoulFlames());
        shards = Geometry("Shards", s => s.BlinkShell(false));
        motes = Geometry("Motes", s => s.BlinkShell(true));
        for (int i=0; i<4; ++i) Runes[i] = Geometry("Carving" + i, s => s.Runes(i));
        var paths = Stages.Select(Prefab).ToList();
        var names = Stages.Select(stage => "cm_fx_" + stage).ToList();
        const string sight = "Assets/Blinding.shader";
        var shader = AssetDatabase.LoadAssetAtPath<Shader>(sight);
        if (!shader || ShaderUtil.ShaderHasError(shader)) throw new InvalidDataException("Invalid Blinding shader");
        paths.Add(sight);
        names.Add("cm_blinding");
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, new[] {
            GraphicsDeviceType.Direct3D11, GraphicsDeviceType.Vulkan, GraphicsDeviceType.OpenGLCore });
        int beforeSounds = paths.Count;
        AddSounds(paths, names);
        AssetDatabase.SaveAssets();
        Directory.CreateDirectory("Output");
        var build = new AssetBundleBuild { assetBundleName = Bundle, assetNames = paths.ToArray(),
            addressableNames = names.ToArray() };
        var result = BuildPipeline.BuildAssetBundles("Output", new[]{build},
            BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.StrictMode, BuildTarget.StandaloneWindows64);
        if (!result || result.GetAllAssetBundles().Length != 1) throw new Exception("Modifier bundle build failed.");
        Debug.Log($"CMFX built {new FileInfo("Output/" + Bundle).Length} bytes, {paths.Count - beforeSounds} audio clips");
    }

    private static void AddSounds(List<string> paths, List<string> names)
    {
        if (Environment.GetCommandLineArgs().Contains("-requireFoley"))
            foreach (ModifierSound sound in Enum.GetValues(typeof(ModifierSound)))
            {
                string bank = "Assets/Audio/" + sound;
                if (!Directory.Exists(bank) || Directory.GetFiles(bank, "*.wav").Length is < 3 or > 5)
                    throw new InvalidDataException($"Expected 3–5 Foley variants for {sound}.");
            }
        if (!Directory.Exists("Assets/Audio")) return;
        foreach (string folder in Directory.GetDirectories("Assets/Audio").OrderBy(p => p, StringComparer.Ordinal))
        {
            string key = Path.GetFileName(folder);
            if (!Enum.TryParse(key, true, out ModifierSound sound) || !Enum.IsDefined(typeof(ModifierSound), sound) ||
                !string.Equals(key, sound.ToString(), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Unknown modifier sound folder: {key}");

            int variant = 0;
            foreach (string file in Directory.GetFiles(folder).OrderBy(p => p, StringComparer.Ordinal))
            {
                if (file.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) continue;
                string path = file.Replace('\\', '/');
                // Keep the exact sample boundary of the two continuous channel beds.
                if (path.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) &&
                    (sound == ModifierSound.VoidLoop || sound == ModifierSound.NecromancerCast))
                {
                    var importer = (AudioImporter)AssetImporter.GetAtPath(path);
                    var settings = importer.defaultSampleSettings;
                    settings.compressionFormat = AudioCompressionFormat.PCM;
                    settings.loadType = AudioClipLoadType.DecompressOnLoad;
                    settings.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
                    importer.defaultSampleSettings = settings;
                    importer.SaveAndReimport();
                }
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (!clip || clip.samples <= 0) throw new InvalidDataException($"Invalid audio clip: {path}");
                paths.Add(path);
                names.Add(sound.Address(variant++));
            }
        }
    }

    private static Mesh Geometry(string name, Action<ModifierMesh> draw)
    {
        var shape = new ModifierMesh();
        draw(shape);
        var mesh = shape.Finish(name);
        AssetDatabase.CreateAsset(mesh,Dir+name+".asset");
        return mesh;
    }

    private static Material MaterialFor(string name, Texture2D texture)
    {
        var material = new Material(Shader.Find("Sprites/Default"));
        if (texture) material.mainTexture = texture;
        AssetDatabase.CreateAsset(material,Dir+name+".mat");
        return material;
    }

    private static Texture2D Shape(bool smoke)
    {
        const int size = 32;
        var tex = new Texture2D(size,size,TextureFormat.RGBA32,false) {
            filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp
        };
        for (int y=0; y<size; ++y)
        for (int x=0; x<size; ++x)
        {
            float dx=(x-15.5f)/16, dy=(y-15.5f)/16;
            float noise=Mathf.PerlinNoise(13+dx*3,9+dy*3);
            float alpha=smoke ? (0.83f-dx*dx-dy*dy+0.62f*(noise-0.5f))*1.34f :
                (0.92f-Mathf.Abs(dx)*1.75f-Mathf.Abs(dy))*8;
            alpha=Mathf.Round(Mathf.Clamp01(alpha)*6)/6;
            tex.SetPixel(x,y,new Color(1,1,1,alpha));
        }
        tex.Apply(false,true);
        AssetDatabase.CreateAsset(tex,Dir+(smoke ? "Vapour" : "Splinter")+".asset");
        return tex;
    }

    // A soft, ragged billboard for expanding vapour. Keep the tiny chips point filtered.
    private static Texture2D Cloud()
    {
        const int size = 64;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) {
            filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
        };
        for (int y = 0; y < size; ++y)
        for (int x = 0; x < size; ++x)
        {
            float u = (x - 31.5f) / 32, v = (y - 31.5f) / 32;
            float roll = Mathf.PerlinNoise(u * 2.5f + 42, v * 2.5f + 8);
            float grit = Mathf.PerlinNoise(u * 8 + 12, v * 8 + 16);
            float a = Mathf.Clamp01(1 - (u*u + v*v) * 1.12f);
            float density = Mathf.Clamp01((roll * .74f + grit * .26f - .21f) * 2.5f);
            tex.SetPixel(x, y, new Color(1, 1, 1, a * a * density));
        }
        tex.Apply(false, true);
        AssetDatabase.CreateAsset(tex, Dir + "Cloud.asset");
        return tex;
    }

    // One flash, two short-lived particle populations. Bursts never register game objects with ZNetScene.
    private static void BurstParticles(GameObject root, string id, float seconds, bool haze)
    {
        bool vortex = id == "vortex", reflect = id == "reflection", death = id == "deathward";
        bool blood = id == "vampiric", inward = vortex || blood;
        (int clouds, int chips, Color32 core, Color32 edge) = id switch
        {
            "vortex" => (9, 13, new Color32(166, 230, 255, 255), new Color32(71, 67, 150, 255)),
            "reflection" => (5, 12, new Color32(255, 230, 174, 255), new Color32(202, 64, 37, 255)),
            "reaping" => (12, 13, new Color32(205, 249, 178, 255), new Color32(44, 146, 111, 255)),
            "deathward" => (13, 20, new Color32(255, 244, 187, 255), new Color32(229, 126, 40, 255)),
            "vampiric" => (8, 12, new Color32(249, 94, 76, 255), new Color32(118, 9, 28, 255)),
            _ => throw new ArgumentException(id)
        };
        var ps = Child(root, haze ? "Veil" : "Flecks").AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = false;
        main.duration = seconds;
        main.playOnAwake = true;
        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
        main.simulationSpace = inward ? ParticleSystemSimulationSpace.Local : ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Shape;
        int count = haze ? clouds : chips;
        main.maxParticles = count;
        main.startLifetime = new ParticleSystem.MinMaxCurve(seconds * (haze ? .51f : .33f), seconds * (haze ? .91f : .82f));
        main.startSize = haze ? new ParticleSystem.MinMaxCurve(reflect ? .29f : .54f, reflect ? .78f : 1.25f)
                              : new ParticleSystem.MinMaxCurve(.052f, death ? .157f : .132f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0, 2 * Mathf.PI);
        main.startSpeed = reflect ? new ParticleSystem.MinMaxCurve(haze ? .6f : 4.2f, haze ? 1.45f : 7.6f)
            : death ? new ParticleSystem.MinMaxCurve(.12f, haze ? .55f : 1.3f) : new ParticleSystem.MinMaxCurve(0, .15f);
        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = reflect ? ParticleSystemShapeType.Cone : vortex ? ParticleSystemShapeType.Circle : ParticleSystemShapeType.Sphere;
        shape.radius = reflect ? .24f : vortex ? .74f : blood ? 1.28f : 1.12f;
        shape.radiusThickness = reflect ? 1f : vortex ? .55f : .24f;
        shape.rotation = new Vector3(-90f, 0, 0);
        if (reflect) shape.angle = haze ? 44f : 27f;
        var motion = ps.velocityOverLifetime;
        motion.enabled = true;
        motion.space = inward ? ParticleSystemSimulationSpace.Local : ParticleSystemSimulationSpace.World;
        motion.y = reflect ? -.48f : vortex ? .1f : blood ? .05f : haze ? .78f : death ? 1.45f : 1.65f;
        if (inward)
        {
            motion.radial = vortex ? -1.3f : -2.45f;
            motion.orbitalY = vortex ? 3.8f : -.92f;
        }
        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.EaseInOut(0, haze ? .52f : 1, 1, haze ? 1.52f : .27f));
        var emission = ps.emission;
        emission.enabled = true;
        emission.rateOverTime = 0;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0, (short)count) });
        var tint = ps.colorOverLifetime;
        tint.enabled = true;
        var gradient = new Gradient();
        Color first = haze ? Color.Lerp(edge, core, blood ? .31f : .58f) : core;
        gradient.SetKeys(new[] { new GradientColorKey(first, 0), new GradientColorKey(edge, 1) },
            new[] { new GradientAlphaKey(haze ? 0 : .83f, 0), new GradientAlphaKey(haze ? .64f : 1f, haze ? .17f : .06f),
                new GradientAlphaKey(haze ? .36f : .91f, .52f), new GradientAlphaKey(0, 1) });
        tint.color = gradient;
        var renderer = ps.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.sharedMaterial = haze ? cloud : dust;
        renderer.sortingOrder = haze ? 0 : 3;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
    }

    private static GameObject Child(GameObject root, string name)
    {
        var node = new GameObject(name);
        node.transform.SetParent(root.transform,false);
        return node;
    }

    private static void Layer(GameObject obj, Mesh mesh, int order)
    {
        obj.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = obj.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = solid;
        renderer.sortingOrder = order;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
    }

    private static string Prefab(string id)
    {
        string name = "cm_fx_" + id;
        var root = new GameObject(name);
        string stage=id.Substring(id.IndexOf('_')+1);
        bool necro=id.StartsWith("necromancer_"), blink=id.StartsWith("blink_");
        bool burst = stage == id;
        if (burst)
        {
            Layer(root,Geometry(id+"_body", s => s.Burst(id,false)),1);
            Layer(Child(root,"Whorl"),Geometry(id+"_traces", s => s.Burst(id,true)),2);
        }
        else
        {
            Layer(root,necro ? grave : blink ? shards : edge,1);
            Layer(Child(root,"Whorl"),necro ? flames : blink ? motes : spiral,2);
        }
        if (!necro && !blink && (stage == "channel" || stage == "cancel"))
            for (int i=0;i<4;i++) Layer(Child(root,"Runes"+i),Runes[i],3);
        if (!blink && !burst)
        {
            Particles(root,stage,true,necro);
            Particles(root,stage,false,necro);
        }
        if (blink || id == "necromancer_raise")
        {
            bool arrival = stage == "arrival";
            Afterimage(root, blink, arrival, true);
            Afterimage(root, blink, arrival, false);
        }
        var glow = Child(root,"Glow").AddComponent<Light>();
        glow.transform.localPosition = blink ? Vector3.zero : Vector3.up * 0.48f;
        glow.type = LightType.Point;
        glow.shadows = LightShadows.None;
        glow.range = blink ? 4.9f : 4.8f;
        glow.intensity = 1.1f;
        glow.color = necro ? new Color(.18f,1,.58f) : blink ? new Color(.25f,.73f,1) : new Color(0.56f,0.24f,1f);
        if (burst)
        {
            (Color color, float particleSeconds) = id switch
            {
                "vortex" => (new Color(.32f,.50f,.96f), .52f),
                "reflection" => (new Color(1f,.36f,.17f), .48f),
                "reaping" => (new Color(.29f,.85f,.52f), 1f),
                "deathward" => (new Color(1f,.69f,.34f), 1.36f),
                "vampiric" => (new Color(.93f,.085f,.075f), .54f),
                _ => throw new ArgumentException(id)
            };
            glow.transform.localPosition = Vector3.zero;
            glow.color = color;
            glow.range = id == "deathward" ? 5f : 2.7f;
            BurstParticles(root, id, particleSeconds, true);
            BurstParticles(root, id, particleSeconds, false);
        }
        else if (id == "necromancer_channel")
        {
            Particles(Child(root,"Caster"),stage,false,true);
        }
        string path=Dir+name+".prefab";
        if (!PrefabUtility.SaveAsPrefabAsset(root,path)) throw new Exception(path);
        Object.DestroyImmediate(root);
        return path;
    }

    // A brief veil and a few longer-lived fragments at the successful transition.
    // Emit from the current shell in world space so the wake survives the mesh contracting.
    private static void Afterimage(GameObject root, bool blink, bool arrival, bool haze)
    {
        string name = blink ? (haze ? "Haze" : "Afterglow") : (haze ? "Earth" : "Stone");
        var ps = Child(root,name).AddComponent<ParticleSystem>();
        ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = false;
        main.playOnAwake = true;
        main.duration = blink ? .8f : 1f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Shape;
        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
        short count = (short)(blink ? (haze ? 15 : 21) : (haze ? 10 : 14));
        main.maxParticles = count;
        main.startRotation = new ParticleSystem.MinMaxCurve(0,2*Mathf.PI);
        var emission = ps.emission;
        emission.rateOverTime = 0;
        emission.SetBursts(new[] { new ParticleSystem.Burst(blink || haze ? 0 : .04f,count) });
        var shape = ps.shape;
        shape.enabled = true;
        var motion = ps.velocityOverLifetime;
        motion.enabled = true;
        motion.space = ParticleSystemSimulationSpace.World;
        Color first, last;
        if (blink)
        {
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 1.08f;
            shape.radiusThickness = .16f;
            main.startLifetime = haze ? new ParticleSystem.MinMaxCurve(.27f,.51f)
                                      : new ParticleSystem.MinMaxCurve(.39f,.68f);
            main.startSize = haze ? new ParticleSystem.MinMaxCurve(.63f,1.19f)
                                  : new ParticleSystem.MinMaxCurve(.05f,.13f);
            main.startSpeed = 0;
            motion.radial = arrival ? (haze ? 1.45f : 2.02f) : (haze ? -1.74f : -.92f);
            motion.y = haze ? .2f : .52f;
            motion.orbitalY = arrival ? .24f : -.32f;
            first = haze ? new Color(.54f,.88f,1f) : new Color(.94f,1f,1f);
            last = new Color(.19f,.44f,.84f);
        }
        else
        {
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.rotation = new Vector3(-90,0,0);
            shape.radius = 1.13f;
            shape.radiusThickness = .67f;
            main.startLifetime = haze ? new ParticleSystem.MinMaxCurve(.57f,.93f)
                                      : new ParticleSystem.MinMaxCurve(.36f,.72f);
            main.startSize = haze ? new ParticleSystem.MinMaxCurve(.78f,1.43f)
                                  : new ParticleSystem.MinMaxCurve(.09f,.24f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(.35f,haze ? 1.27f : 1.89f);
            main.gravityModifier = haze ? 0 : 1f;
            motion.y = haze ? .43f : 3.42f;
            first = haze ? new Color(.76f,.61f,.39f) : Color.white;
            last = haze ? new Color(.41f,.4f,.28f) : new Color(.48f,.56f,.47f);
            var spin = ps.rotationOverLifetime;
            spin.enabled = true;
            spin.z = haze ? .53f : 7.5f;
        }
        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1,AnimationCurve.EaseInOut(0,haze ? .6f : 1,1,haze ? 1.63f : .3f));
        var tint = ps.colorOverLifetime;
        tint.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(new[] { new GradientColorKey(first,0), new GradientColorKey(last,1) },
            new[] { new GradientAlphaKey(haze ? 0 : 1,0), new GradientAlphaKey(haze ? .75f : 1,.19f),
                    new GradientAlphaKey(haze ? .36f : .86f,.56f), new GradientAlphaKey(0,1) });
        tint.color = gradient;
        var renderer = ps.GetComponent<ParticleSystemRenderer>();
        bool stone = !blink && !haze;
        renderer.renderMode = stone ? ParticleSystemRenderMode.Mesh : ParticleSystemRenderMode.Billboard;
        if (stone) renderer.mesh = Geometry("StoneChip",s => s.StoneChip());
        renderer.sharedMaterial = haze ? cloud : stone ? solid : dust;
        renderer.sortingOrder = haze ? 4 : 5;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
    }

    private static void Particles(GameObject root, string stage, bool smoke, bool necro)
    {
        bool channel=stage=="channel", outward=stage=="arrival", fading=stage=="cancel";
        var ps = Child(root,smoke ? "Mist" : "Embers").AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main=ps.main;
        main.loop=channel;
        main.duration=channel ? 2 : 0.6f;
        main.prewarm=channel;
        main.simulationSpace=ParticleSystemSimulationSpace.Local;
        main.startLifetime=channel ? new ParticleSystem.MinMaxCurve(0.67f,1.15f)
            : new ParticleSystem.MinMaxCurve(0.28f,outward ? 0.8f : 0.54f);
        main.startSize=smoke ? new ParticleSystem.MinMaxCurve(0.82f,1.72f)
            : new ParticleSystem.MinMaxCurve(0.07f,0.19f);
        main.startRotation=new ParticleSystem.MinMaxCurve(0,2*Mathf.PI);
        main.startSpeed=0;
        main.maxParticles=smoke ? 20 : 52;
        var shape=ps.shape;
        shape.shapeType=ParticleSystemShapeType.Circle;
        shape.rotation=new Vector3(-90,0,0);
        shape.radius=outward ? 0.55f : 2.24f;
        shape.radiusThickness=outward || fading ? 1 : 0.32f;
        var velocity=ps.velocityOverLifetime;
        velocity.enabled=true;
        velocity.space=ParticleSystemSimulationSpace.Local;
        velocity.radial=outward ? 2.8f : fading ? 0.56f : channel ? -1.75f : -4.55f;
        velocity.orbitalY=outward ? -0.28f : fading ? 0.05f : 0.34f;
        velocity.y=outward ? (smoke ? 2.4f : 4.7f) : fading ? 1.32f : smoke ? 0.68f : 1.24f;
        var emission=ps.emission;
        emission.rateOverTime=channel ? (smoke ? 12 : 29) : 0;
        if (!channel) emission.SetBursts(new[]{new ParticleSystem.Burst(0,(short)(smoke ? 13 : 37))});
        var color=ps.colorOverLifetime;
        color.enabled=true;
        var gradient=new Gradient();
        Color first=smoke ? new Color(0.34f,0.16f,0.52f) : new Color(1,0.91f,0.65f);
        Color last=smoke ? new Color(0.68f,0.39f,0.91f) : new Color(0.78f,0.45f,1);
        if (necro)
        {
            bool caster=root.name=="Caster";
            first=smoke ? new Color(.08f,.42f,.24f) : new Color(.97f,1,.69f);
            last=smoke ? new Color(.18f,.82f,.63f) : new Color(.24f,1,.67f);
            shape.radius=caster ? .56f : channel ? 1.54f : .86f;
            velocity.radial=caster ? -.24f : channel ? -.74f : .66f;
            velocity.y=caster ? 1.12f : channel ? (smoke ? .52f : 1.54f) : smoke ? 2.3f : 4.2f;
            main.startSize=smoke ? new ParticleSystem.MinMaxCurve(.48f,1.22f)
                : new ParticleSystem.MinMaxCurve(.053f,caster ? .24f : .135f);
            if (caster) emission.rateOverTime=17;
            if (!channel) main.startLifetime=new ParticleSystem.MinMaxCurve(.49f,1.02f);
        }
        else if (smoke)
        {
            // Soft billows inside the carvings. The rim alone describes the escape radius.
            shape.radius = outward ? .48f : 1.48f;
            shape.radiusThickness = .59f;
            main.startSize = new ParticleSystem.MinMaxCurve(.83f,1.55f);
            velocity.orbitalY = outward ? -.53f : fading ? .11f : .76f;
            velocity.radial = outward ? 2.4f : fading ? .39f : channel ? -1.05f : -2.68f;
            velocity.y = outward ? 2.24f : fading ? .96f : .47f;
            first = new Color(.64f,.39f,.82f);
            last = new Color(.14f,.075f,.25f);
            var spin = ps.rotationOverLifetime;
            spin.enabled = true;
            spin.z = new ParticleSystem.MinMaxCurve(-1.12f,.69f);
        }
        gradient.SetKeys(new[]{new GradientColorKey(first,0),new GradientColorKey(last,1)},
            new[]{new GradientAlphaKey(channel ? 0 : 0.7f,0),new GradientAlphaKey(smoke ? (necro ? .46f : .77f) : 1,.23f),
                  new GradientAlphaKey(0,1)});
        color.color=gradient;
        var renderer=ps.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode=ParticleSystemRenderMode.Billboard;
        renderer.sharedMaterial=smoke ? (necro ? fog : cloud) : dust;
        renderer.sortingOrder=smoke ? 4 : 5;
        renderer.shadowCastingMode=ShadowCastingMode.Off;
        renderer.receiveShadows=false;
    }
}
