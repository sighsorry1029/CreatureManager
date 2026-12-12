using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

// Geometry in metres, vertex colours on the game's unlit sprite shader.
internal sealed class ModifierMesh
{
    private readonly List<Vector3> points = new();
    private readonly List<Color32> colors = new();
    private readonly List<int> triangles = new();
    private const float Turn = 2 * PI;
    private static readonly Color32 Ink = new(15, 9, 27, 250);
    private static readonly Color32 Amethyst = new(105, 49, 164, 222);
    private static readonly Color32 Lilac = new(194, 128, 248, 235);
    private static readonly Color32 Ivory = new(255, 227, 184, 255);
    private static Vector3 At(float a, float r) => new(Cos(a)*r, 0, Sin(a)*r);

    private void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color32 inner, Color32 outer)
        => Quad(a,b,c,d,inner,outer,outer,inner);

    private void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color32 ca, Color32 cb, Color32 cc, Color32 cd)
    {
        int n = points.Count;
        points.Add(a); points.Add(b); points.Add(c); points.Add(d);
        colors.Add(ca); colors.Add(cb); colors.Add(cc); colors.Add(cd);
        triangles.AddRange(new[] { n, n+2, n+1, n, n+3, n+2 });
    }

    private void Band(float a, float b, float r0, float r1, Color32 inner, Color32 outer, float taper = 0)
        => Quad(At(a,r0), At(a,r1), At(b,r1+taper), At(b,r0+taper), inner, outer);

    internal void Boundary()
    {
        const int n = 96;
        var noise = new System.Random(417);
        for (int i = 0; i < n; ++i)
        {
            float a = Turn*i/n, b = Turn*(i+1)/n;
            // Keep a continuous readable edge at exactly the gameplay radius.
            Band(a,b,0,1.73f,Ink,new Color32(44,19,69,239));
            Band(a,b,1.73f,2.39f,new Color32(24,13,44,245),new Color32(65,33,87,224));
            Band(a,b,2.39f,2.5f,Amethyst,Lilac);
            Band(a,b,2.49f,2.5f,Lilac,Ivory);
            // Broken stone teeth and short veils of light extend inwards from the rim.
            float chip = 1.67f - (float)noise.NextDouble()*0.26f;
            Quad(At(a,chip), At(a,1.69f), At(b,1.69f), At(b,1.64f), Ink, Amethyst);
            float h = (i%6 == 0 ? 0.52f : 0.1f) + (float)noise.NextDouble()*0.29f;
            Vector3 tip = At(b,2.26f)+Vector3.up*h;
            Quad(At(a,2.39f),tip,tip+At(b+PI/2,0.045f),At(b,2.39f),
                new Color32(179,96,249,128),new Color32(145,74,213,0));
            if (i%6 == 0)
                Quad(At(a,2.43f),tip,tip+At(b+PI/2,0.024f),At(a+0.022f,2.43f),
                    new Color32(255,208,156,211),new Color32(212,139,255,0));
            if (i%6 != 5)
            {
                Band(a,b,1.68f,1.735f,Amethyst,Lilac);
                Band(a,b,2.32f,2.35f,Lilac,Amethyst);
            }
            if (i%6 == 0)
            {
                float p = a + Turn/192;
                Quad(At(p,1.62f), At(a,2.03f), At(p,2.43f), At(b,2.03f), Amethyst,Lilac);
                Quad(At(p,1.85f), At(p-.018f,2.03f), At(p,2.23f), At(p+.018f,2.03f), Lilac,Ivory);
            }
        }
    }

    // Line segments on a 3x3 grid, arranged in groups of four around the rim.
    private static readonly string[] Marks = {
        "172406", "170225", "062826", "170448", "081726", "061528", "080626", "172404",
        "170442", "062808", "172648", "061328", "171526", "06282446", "170428", "082617"
    };

    internal void Runes(int sector)
    {
        for (int i = 4*sector; i < 4*sector+4; i++)
        {
            float angle = Turn*(i + 0.5f)/16 + Turn/192;
            Vector3 forward = At(angle,1), right = At(angle + PI/2,1);
            Vector3 P(char number)
            {
                int k = number - '0';
                return forward*(2.03f + (1-k/3)*0.193f) + right*((k%3-1)*0.134f);
            }
            string glyph = Marks[i];
            for (int j = 0; j < glyph.Length; j += 2)
            {
                Vector3 a = P(glyph[j]), b = P(glyph[j+1]);
                Vector3 side = Vector3.Cross((b-a).normalized,Vector3.up)*0.024f;
                Quad(a-side,a+side,b+side,b-side,Ivory,new Color32(238,177,248,255));
            }
        }
    }

    internal void Swirl()
    {
        // Keep the carved rim fixed. Break up the moving ribbons as they meet the dark centre.
        var noise = new System.Random(18);
        float Rand() => (float)noise.NextDouble();
        for (int j=0; j<13; ++j)
        {
            float start = Turn*j/13 + Rand()*.43f, r = .22f + Rand()*.58f;
            float length = 1.5f + Rand()*2.25f, radius = 1.28f + Rand()*.35f;
            float width = .08f + .18f*Rand(), lift = .04f + Rand()*.16f;
            Color32 tint = Color32.Lerp(new Color32(82,37,128,123), new Color32(181,98,225,202),Rand());
            Vector3 Point(float t, float side)
            {
                float arc = Sin(PI*t);
                float angle = start + t*length + .08f*Sin(9*t+j);
                return At(angle,Lerp(r,radius,t) + side*arc*width) + Vector3.up*(arc*lift*(1-.48f*side));
            }
            for (int i=0; i<15; ++i)
            {
                float t=i/15f, s=(i+1)/15f;
                Quad(Point(t,0),Point(t,1),Point(s,1),Point(s,0),new Color32(10,4,27,65),tint);
                if (i>3 && Rand()>.45f)
                    Quad(Point(t,.72f),Point(t,1),Point(s,1),Point(s,.91f),tint,j%4==0 ? Lilac : Amethyst);
            }
        }
        for (int i=0; i<32; ++i)
        {
            float a=Turn*i/32, b=Turn*(i+1)/32;
            Band(a,b,0,.49f,new Color32(5,2,12,255),new Color32(12,6,25,202));
            Band(a,b,.49f,.79f,new Color32(12,6,25,202),new Color32(36,9,53,0));
        }
    }

    internal void GraveSeal()
    {
        Color32 mire = new(6,34,30,222), moss = new(29,135,96,200), jade = new(90,250,175,255);
        for (int i=0; i<80; ++i)
        {
            float a=Turn*i/80, b=Turn*(i+1)/80;
            Band(a,b,0,1.53f,new Color32(7,39,36,91),mire);
            Band(a,b,1.53f,1.59f,moss,jade);
            Band(a,b,1.59f,2.01f,mire,new Color32(7,44,33,244));
            Band(a,b,2.01f,2.06f,jade,moss);
            if (i%5 != 4) Band(a,b,2.11f,2.135f,moss,jade);
            if (i%5 != 0) continue;
            Vector3 axis=At(a,1), side=At(a+PI/2,1);
            Vector3 p=axis*1.8f;
            Quad(p-side*.1f,p+axis*.17f,p+side*.1f,p-axis*.17f,jade,Ivory);
            Quad(p-side*.05f,p+axis*.095f,p+side*.05f,p-axis*.095f,mire,moss);
            Quad(p+side*.2f-axis*.16f,p+side*.24f-axis*.16f,p+side*.24f+axis*.10f,p+side*.2f+axis*.15f,jade,Ivory);
            float branch = i%2 == 0 ? .14f : -.14f;
            Quad(p+side*.23f,p+side*.23f-axis*.05f,p+side*.36f+axis*(branch-.05f),p+side*.36f+axis*branch,jade,Ivory);
        }
        // Root and two branching antlers at the centre of the seal.
        void Stroke(float x,float z,float u,float v,float w)
        {
            Vector3 a=new(x,0,z), b=new(u,0,v), n=Vector3.Cross(Vector3.up,(b-a).normalized)*w;
            Quad(a-n,a+n,b+n*.52f,b-n*.52f,jade,Ivory);
        }
        Stroke(0,-1.16f,0,1.27f,.066f);
        foreach (int s in new[]{-1,1})
        {
            Stroke(0,-.1f,.82f*s,.55f,.063f);
            Stroke(.8f*s,.54f,.78f*s,1.05f,.044f);
            Stroke(.45f*s,.25f,.43f*s,.78f,.04f);
            Stroke(.61f*s,.39f,1.19f*s,.43f,.047f);
            Stroke(0,-.52f,.5f*s,-.86f,.057f);
            Stroke(.5f*s,-.86f,.31f*s,-1.17f,.043f);
        }
    }

    internal void SoulFlames()
    {
        var rng = new System.Random(813);
        float Rand() => (float)rng.NextDouble();
        for (int i=0;i<12;i++)
        {
            float a=Turn*(i+Rand()*.71f)/12, h=.38f+Rand()*.68f;
            Vector3 p=At(a,1.18f+.26f*Rand()), side=At(a+PI/2,.07f+.14f*Rand());
            Vector3 low=p+Vector3.up*(h*.24f), mid=p+side*.83f+Vector3.up*(h*.56f);
            Vector3 tip=p*.86f+side*(1.36f+Rand())+Vector3.up*h;
            Color32 dark=new(43,135,86,0), jade=new(89,224,151,132), light=new(193,255,200,220);
            Quad(p-side,p+side,low+side,low-side*.51f,dark,dark,jade,light);
            Quad(low-side*.51f,low+side,mid+side*.31f,mid-side*.49f,light,jade,jade,jade);
            Quad(mid-side*.49f,mid+side*.31f,tip,tip-side*.1f,jade,jade,dark,dark);
            Quad(low-side*.28f,low+side*.24f,mid,mid-side*.12f,light,light,jade,dark);
        }
    }

    internal void StoneChip()
    {
        // Uneven faces with baked shading. This is a particle, with no physics or game prefab.
        Vector3 top = new(.12f,.58f,-.08f), bottom = new(-.16f,-.32f,.07f);
        Color32 light = new(208,189,142,255), dark = new(55,46,36,255);
        for (int i=0; i<5; ++i)
        {
            Vector3 a=At(Turn*i/5,.48f), b=At(Turn*(i+1)/5,.48f);
            Color32 face = i%2 == 0 ? new Color32(171,146,97,255) : new Color32(106,86,61,255);
            Quad(a,top,b,bottom,face,light,face,dark);
        }
    }

    // Two unit shells. Animate their transforms, never rebuild the geometry on a blink.
    internal void BlinkShell(bool dust)
    {
        const int count = 34;
        var random = new System.Random(dust ? 1722 : 1721);
        float Rand() => (float)random.NextDouble();
        Color32 edge = new(46,145,255,10), lit = new(222,252,255,255);
        Color32 mid = new(82,207,255,219), dim = new(33,135,247,92);
        for (int i = 0; i < count; ++i)
        {
            float y = 1f - 1.82f*(i+.5f)/count;
            float angle = (dust ? i+count : i)*2.3999632f + .25f*Rand();
            Vector3 axis = At(angle,Sqrt(1-y*y)) + Vector3.up*y;
            Vector3 side = At(angle+PI/2,1);
            Vector3 center = axis*(1 + .07f*Rand());
            float width = (dust ? .015f : .036f)*(.61f+.86f*Rand());
            Vector3 length = axis*((dust ? .04f : .23f)*(.44f+1.02f*Rand()));
            Vector3 tip = center + .79f*length, tail = center - .39f*length;
            Vector3 across = side*width;
            Quad(tail,center+across*1.7f,tip,center-across*1.7f,edge,dim,mid,edge);
            Quad(tail,center+across,tip,center-across,dim,lit,lit,mid);
            if (!dust)
            {
                Vector3 normal = Vector3.Cross(side,axis)*width;
                Quad(tail,center+normal,tip,center-normal,edge,mid,lit,dim);
            }
        }
    }

    // The local Y axis points out of the hit surface for deflections and up for body effects.
    internal void Burst(string cue, bool traces)
    {
        // Bake the irregular contours once. Only the particle systems vary between plays.
        var rng = new System.Random(traces ? 182 : 616);
        float Rand() => (float)rng.NextDouble();
        void Chip(Vector3 a, Vector3 b, Vector3 side, Color32 edge, Color32 hot)
        {
            Vector3 p = Vector3.Lerp(a, b, .61f + Rand() * .23f);
            Quad(a, p + side, b, p - side * .65f, edge, hot, hot, edge);
            Vector3 cross = Vector3.Cross((b - a).normalized, side);
            Quad(a, p + cross, b, p - cross * .65f, edge, hot, hot, edge);
        }

        if (cue == "vortex")
        {
            // A hollow eye and three interrupted, tapering currents instead of a solid disc.
            Color32 deep = new(53, 45, 113, 0), cold = new(78, 149, 229, 196), crest = new(202, 242, 255, 240);
            for (int j = 0; j < (traces ? 3 : 1); j++)
            {
                float offset = j * Turn / 3 + .4f * Rand(), curl = 4.4f + Rand() * 1.15f;
                Vector3 Curl(float t, float width) =>
                    At(offset + curl*t, .08f + .68f*t + width*Sin(t*PI) + .028f*Sin(t*16 + j)) +
                    Vector3.up * (.06f + .21f*t*t);
                for (int i = 0; i < 28; i++)
                {
                    float u = i / 28f, v = (i + 1) / 28f;
                    if (!traces)
                    {
                        Band(Turn*u, Turn*v, .025f, .24f, deep, new Color32(48, 35, 101, 158));
                        Band(Turn*u, Turn*v, .24f, .67f, new Color32(48, 35, 101, 158), deep);
                        continue;
                    }
                    float w = .054f + Rand() * .059f;
                    Quad(Curl(u, -.09f), Curl(u, w), Curl(v, w), Curl(v, -.09f), deep, cold);
                    if (Rand() < .75f)
                        Quad(Curl(u, w), Curl(u, w + .057f), Curl(v, w + .018f), Curl(v, w), crest, cold);
                }
            }
            return;
        }

        if (cue == "reflection")
        {
            Color32 rust = new(145, 17, 13, 0), ember = new(252, 59, 37, 214);
            for (int i = 0; i < (traces ? 12 : 29); i++)
            {
                float a = i * 2.3999632f;
                if (!traces)
                {
                    if (Rand() < .24f) continue;
                    a = Turn*i / 29;
                    float b = a + Turn / 29, r = .41f + Rand() * .085f;
                    Band(a, b, r - .24f, r, rust, ember);
                    Band(a, b, r, r + .07f, Ivory, rust);
                    continue;
                }
                // The local Y axis points back to the attacker. Taper the return into bright splinters.
                Vector3 tip = At(a, .21f + Rand() * .45f) + Vector3.up * (.65f + Rand() * .88f);
                Chip(tip * (.09f + .31f*Rand()), tip, At(a + PI/2, .023f + Rand()*.035f), ember,
                    i % 3 == 0 ? Ivory : new Color32(255, 170, 103, 245));
            }
            return;
        }

        if (cue == "deathward")
        {
            // Fractured patches of light on an ellipsoid. The animated layer separates upwards.
            Color32 sun = new(255, 209, 113, 215), amber = new(236, 139, 38, 0);
            for (int i = 0; i < (traces ? 24 : 33); i++)
            {
                float a = i * 2.3999632f + Rand() * .26f;
                Vector3 side = At(a + PI/2, 1);
                if (traces)
                {
                    Vector3 p = At(a, .73f + Rand() * .46f) + Vector3.up * (Rand()*1.25f - .71f);
                    Chip(p - Vector3.up * (.09f + Rand() * .27f), p + Vector3.up * (.1f + Rand() * .14f),
                        side * (.015f + .031f*Rand()), amber, Ivory);
                    continue;
                }
                float y = (Rand() - .5f)*1.66f;
                Vector3 n = At(a, Sqrt(1 - y*y)) + Vector3.up*y;
                Vector3 top = Vector3.Cross(n, side);
                Vector3 p0 = n * (.99f + .09f*Rand());
                Vector3 p1 = p0 + top*(.08f + Rand()*.26f), p2 = p0 + side*(.06f + .27f*Rand());
                Quad(p0 - top*.23f, p1 - side*.07f, p1, p2, amber, sun, Ivory, amber);
                Quad(p1 - side*.07f, p1, p2, p2 - top*.03f, sun, Ivory, sun, amber);
            }
            return;
        }

        if (cue == "reaping")
        {
            Color32 jade = new(77, 223, 158, 183), ghost = new(214, 255, 193, 242), mist = new(26, 96, 71, 0);
            for (int i = 0; i < (traces ? 14 : 5); i++)
            {
                float a = i*2.3999632f + Rand()*.36f;
                if (traces)
                {
                    Vector3 p = At(a, .77f + .38f*Rand()) + Vector3.up*(Rand()*1.36f - .63f);
                    Chip(p - Vector3.up*.24f, p + Vector3.up*.05f, At(a + PI/2, .016f + Rand()*.035f), mist, ghost);
                    continue;
                }
                float h = .82f + Rand()*.91f, turn = .69f + Rand()*.98f;
                Vector3 Stream(float t, float w) => At(a + t*turn + w*Sin(t*PI) + .07f*Sin(10*t + a),
                    .89f + .14f*Sin(PI*t)) + Vector3.up*(t*h - .88f);
                for (int j = 0; j < 13; j++)
                {
                    float u = j/13f, v = (j+1)/13f;
                    Quad(Stream(u, -.2f), Stream(u, 0), Stream(v, 0), Stream(v, -.2f), mist, jade);
                    Quad(Stream(u, 0), Stream(u, .092f), Stream(v, .092f), Stream(v, 0),
                        Color32.Lerp(jade, ghost, u), mist, mist, Color32.Lerp(jade, ghost, v));
                }
            }
            return;
        }

        // Use the same paths for the blood beads and their trailing wakes.
        rng = new System.Random(722);
        Color32 red = new(194, 19, 32, 222), shade = new(84, 0, 17, 0), glint = new(255, 139, 109, 234);
        for (int i = 0; i < 13; i++)
        {
            float a = i*2.3999632f + .37f*Rand(), y = Rand()*1.6f - .8f;
            float radius = .81f + Rand()*.3f, size = .039f + .043f*Rand(), length = .16f + Rand()*.31f;
            Vector3 Path(float t) => At(a + length*t, radius + length*t) + Vector3.up*(y + .14f*t*t);
            if (traces)
            {
                Vector3 p = Path(0), side = At(a + PI/2, size), up = Vector3.up*size;
                for (int j = 0; j < 7; ++j)
                {
                    Vector3 Rim(float k) => p + side*Cos(k*Turn/7) + up*Sin(k*Turn/7);
                    Quad(p - At(a, size), Rim(j), p + At(a, size), Rim(j+1), glint, red, red, red);
                }
                continue;
            }
            for (int j = 0; j < 6; ++j)
            {
                float u = j/6f, v = (j+1)/6f;
                Quad(Path(u), Path(u) + Vector3.up*(size*(1-u)), Path(v) + Vector3.up*(size*(1-v)), Path(v),
                    Color32.Lerp(red, shade, u), Color32.Lerp(glint, shade, u),
                    Color32.Lerp(glint, shade, v), Color32.Lerp(red, shade, v));
            }
        }
    }

    internal Mesh Finish(string name)
    {
        var mesh = new Mesh { name = name };
        mesh.SetVertices(points);
        mesh.SetColors(colors);
        mesh.SetTriangles(triangles,0);
        return mesh;
    }
}
