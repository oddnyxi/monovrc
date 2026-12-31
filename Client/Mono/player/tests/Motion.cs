using System;
using System.Globalization;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Text.Json;
using Mono.Player;

static class T
{
    const BindingFlags F = BindingFlags.Instance | BindingFlags.NonPublic;
    static int bad;
    static void Ok(bool b, string s) { Console.WriteLine((b ? "ok   " : "FAIL ") + s); if (!b) bad++; }
    static byte[] You(Skeleton s, Vector3 at, float yaw)
    {
        s.All();
        var b = Packet.Write(s, yaw, 1);
        NebulaLocal.Core.PoseReader.Write(b, 21, new NebulaLocal.Types.Vec3(at.X, at.Y, at.Z), NebulaLocal.Types.Quat.Yaw(yaw), 1);
        return b;
    }

    static void Main(string[] a)
    {
        const float dt = .02f;
        string only = a.Length > 1 ? a[1] : "";
        if (only == "seats")
        {
            var l = new List<object>();
            for (int k = 0; k < 6; k++)
            {
                var b = new Brain { Seat = k }; b.Appear(Vector3.Zero, 0); b.Do("sit");
                for (int i = 0; i < 300; i++) b.Tick(.02f);
                l.Add(b.Me.P.Select(v => { var u = b.Root + Vector3.Transform(v, Quaternion.CreateFromAxisAngle(Vector3.UnitY, b.Yaw * MathF.PI / 180)); return new[] { u.X, u.Y, u.Z }; }).ToArray());
            }
            File.WriteAllText(a[0], JsonSerializer.Serialize(l));
            return;
        }

        var frames = new List<object>();
        var limit = typeof(Brain).GetField("_feet", F);
        if (only != "")
            goto last;
        foreach (var act in new[] { "stand", "walk", "run", "turn" }.Concat(Brain.Known).Append("copy"))
        {
            var br = new Brain { React = false };
            var told = new List<string>();
            br.Tell = told.Add;
            br.Appear(Vector3.Zero, 0);
            var you = new Skeleton();
            for (int s = 0; s < 2; s++)
                (you.M[15 + s * 8], you.M[18 + s * 8], you.M[33 + s * 9], you.M[34 + s * 9], you.M[36 + s * 9]) = (.55f, .9f, -.5f, .2f, .6f);
            if (act is "highfive" or "copy") (you.M[42], you.M[43], you.M[44], you.M[45]) = (.35f, .1f, .8f, .35f);
            var at = new Vector3(0, 0, act is "walk" ? 6 : act is "run" ? 11 : act is "pat" or "highfive" ? .75f : 1.5f);
            br.You = new Seen { Actor = 1 };
            if (act is "pat" or "highfive") br.Near = .8f;
            if (act == "turn") at = new Vector3(1.4f, 0, -.6f);
            br.Copy = act == "copy";
            br.React = false;
            for (int i = 0; i < 100; i++) { br.You.Take(You(you, at, 180), br.Now); br.Tick(dt); if (act is "walk" or "run" or "turn") break; }
            if (Brain.Known.Contains(act)) br.Do(act);
            float slide = 0, jerk = 0, far = 0, sink = 0, back = 0; double tick = 0, worst = 0; int n = 0;
            var last = new Vector3[25]; var lastV = new Vector3[25];
            int steps = act is "dance" ? 400 : act is "walk" or "run" ? 260 : 220;
            for (int i = 0; i < steps; i++)
            {
                if (i % 3 == 0) br.You.Take(You(you, at, 180), br.Now);
                var w = Stopwatch.StartNew(); br.Tick(dt); double ms = w.Elapsed.TotalMilliseconds; tick += ms; if (i > 20) worst = Math.Max(worst, ms); n++;
                var me = br.Me; var feet = (Foot[])limit.GetValue(br);
                var q = Quaternion.CreateFromAxisAngle(Vector3.UnitY, br.Yaw * MathF.PI / 180);
                if (act is "stand" or "walk" or "run" or "turn" or "wave" or "hips" or "nod" or "think")
                    for (int s = 0; s < 2; s++)
                        if (feet[s].Down)
                        {
                            var p = br.Root + Vector3.Transform(me[s == 0 ? B.LFoot : B.RFoot], q);
                            slide = Math.Max(slide, new Vector2(p.X - feet[s].At.X, p.Z - feet[s].At.Z).Length());
                            if (a.Length > 1 && act == a[1] && i < 150) Console.WriteLine($"{i} foot {s} off {(p.X - feet[s].At.X) * 100:0},{(p.Y - .08f - br.Root.Y) * 100:0},{(p.Z - feet[s].At.Z) * 100:0} cm; ahead of root {feet[s].At.Z - br.Root.Z:0.00}; hips {me.Hips.Y:0.00},{me.Hips.Z:0.00} knee {me.M[18 + 8 * s]:0.00} thigh {me.M[15 + 8 * s]:0.00} out {me.M[16 + 8 * s]:0.00} tw {me.M[17 + 8 * s]:0.00} footup {me.M[20 + 8 * s]:0.00}");
                        }
                for (int k = 0; k < 25; k++)
                {
                    var p = br.Root + Vector3.Transform(me.P[k], q); var v = (p - last[k]) / dt;
                    if (i > 1) jerk = Math.Max(jerk, (v - lastV[k]).Length() / dt); last[k] = p; lastV[k] = v;
                }
                if (me.Lowest() < sink) sink = me.Lowest();
                if (me.M.Any(float.IsNaN)) { Ok(false, act + " NaN"); break; }
                if (i % 40 == 0)
                {
                    var b = Packet.Write(me, br.Yaw, 1); var r = new Skeleton(); float size = 1; Packet.Read(b, r, ref size); size = 1; Packet.Read(b, r, ref size);
                    for (int k = 0; k < 25; k++) back = Math.Max(back, Vector3.Distance(r.P[k], me.P[k]));
                }
                int every = act is "dance" ? 50 : act is "walk" or "run" ? 16 : 27;
                if (i % every == every - 1 && frames.Count(f => ((dynamic)f).act == act) < 8)
                    frames.Add(new { act, p = me.P.Select(v => { var u = Vector3.Transform(v, q); return new[] { u.X, u.Y, u.Z }; }).ToArray(), yaw = br.Yaw, z = br.Root.Z });
            }
            Ok(slide < .03f && sink > -.06f && back < .03f && jerk < (act == "run" ? 1200 : 700), $"{act,-10} feet slip {slide * 100:0.0} cm, below floor {-sink * 100:0.0} cm, packet and back {back * 100:0.0} cm, sharpest {jerk:0} m/s2, {tick / n:0.00} ms a tick (worst {worst:0.0})  {string.Join("; ", told.Distinct())}  end {br.Root.Z:0.00}");
        }
        {
            var br = new Brain(); var told = new List<string>(); br.Tell = told.Add; br.Appear(Vector3.Zero, 0); br.You = new Seen { Actor = 1 };
            var you = new Skeleton(); var did = new List<string>(); string was = ""; double heads = 0, talkEnd = 0; int seen = 0, front = 0; float slip = 0, top = 0; var lastHead = Vector3.Zero; var far = new List<float>();
            for (int s = 0; s < 2; s++) (you.M[15 + s * 8], you.M[18 + s * 8], you.M[33 + s * 9], you.M[34 + s * 9], you.M[36 + s * 9]) = (.55f, .9f, -.5f, .2f, .6f);
            var at = new Vector3(0, 0, 1.5f); float yaw = 180;
            for (int i = 0; i < 24000; i++)
            {
                double t = i * .02;
                if (t < 12) at = new Vector3(3 * MathF.Sin((float)t * .5f), 0, 3 * MathF.Cos((float)t * .5f));
                if (i == 9000) yaw = 20;
                if (i % 5 == 0) br.You.Take(You(you, at, yaw), br.Now);
                if (i is 15000 or 18000) { br.Talk(Enumerable.Range(0, 400).Select(k => Math.Max(0, MathF.Sin(k * .35f)) * (k % 90 < 70 ? 1 : 0)).ToArray()); }
                if (i is 14500) br.Think(6);
                br.Tick(.02f);
                if (br.Doing != was) { was = br.Doing; if (was != "") did.Add(was); }
                var q = Quaternion.CreateFromAxisAngle(Vector3.UnitY, br.Yaw * MathF.PI / 180);
                var feet = (Foot[])limit.GetValue(br);
                for (int s = 0; s < 2; s++) if (feet[s].Down && !(was is "crouch" or "sit" or "wave")) { var p = br.Root + Vector3.Transform(br.Me[s == 0 ? B.LFoot : B.RFoot], q); slip = Math.Max(slip, new Vector2(p.X - feet[s].At.X, p.Z - feet[s].At.Z).Length()); }
                var h = Vector3.Transform(Vector3.Transform(Vector3.UnitZ, br.Me.Turn(B.Head)), q); if (i > 0) top = Math.Max(top, MathF.Acos(Math.Clamp(Vector3.Dot(h, lastHead), -1, 1)) * 57.3f / .02f); lastHead = h;
                if (t > 14) { far.Add(Vector3.Distance(br.Root, at)); seen++; if (Vector3.Dot(br.Root - at, Seen.Ahead(yaw)) > 0) front++; }
                if (br.Me.M.Any(float.IsNaN)) { Ok(false, "life NaN"); break; }
                if (t > 14 && i % 375 == 0) { var act = i is >= 15000 and < 15400 or >= 18000 and < 18400 ? "talking" : "life " + (int)(t / 60 + 1) + " min"; frames.Add(new { act, p = br.Me.P.Select(v => { var u = Vector3.Transform(v, q); return new[] { u.X, u.Y, u.Z }; }).ToArray(), yaw = br.Yaw, z = 0 }); }
                if (i is 15060 or 15120 or 15180 or 15240 or 15300 or 15360 or 18060) frames.Add(new { act = "talking", p = br.Me.P.Select(v => { var u = Vector3.Transform(v, q); return new[] { u.X, u.Y, u.Z }; }).ToArray(), yaw = br.Yaw, z = 0 });
            }
            int same = 0; for (int i = 1; i < did.Count; i++) if (did[i] == did[i - 1]) same++;
            Ok(same == 0 && did.Distinct().Count() > 8 && slip < .03f && top < 700, $"8 minutes: {did.Count} habits, {did.Distinct().Count()} kinds, {same} twice in a row; strolls {told.Count(x => x.StartsWith("having"))}; feet slip {slip * 100:0.0} cm; fastest head turn {top:0} deg/s; {far.Min():0.0} to {far.Max():0.0} m away");
            Console.WriteLine("     " + string.Join(", ", did));
            Ok(front > .7 * seen && far.Min() > .55f, $"in front of them {100 * front / seen}% of the time, never closer than {far.Min():0.00} m");
        }
        File.WriteAllText(a[0], JsonSerializer.Serialize(frames));

        void See(string what, Action<Skeleton, double> pose, string want, float far = 1.4f, Func<double, float> up = null)
        {
            var br = new Brain(); var told = new List<string>(); br.Tell = told.Add; br.Appear(Vector3.Zero, 0); br.You = new Seen { Actor = 1 };
            var you = new Skeleton();
            for (int i = 0; i < (what == "told to stand" ? 2400 : 900); i++)
            {
                double t = i * .02 - 8;
                if (i % 5 == 0)
                {
                    Array.Clear(you.M); you.Hips = new Vector3(0, .955f, 0);
                    for (int s = 0; s < 2; s++)
                        (you.M[15 + s * 8], you.M[18 + s * 8], you.M[33 + s * 9], you.M[34 + s * 9], you.M[36 + s * 9]) = (.55f, .9f, -.5f, .2f, .6f);
                    if (t > 0 && t < (what == "told to stand" ? 99 : 6)) pose(you, t);
                    br.You.Take(You(you, new Vector3(0, up != null && t > 0 ? up(t) : 0, far), 180), br.Now);
                }
                br.Tick(.02f);
                if (what == "told to stand" && Math.Abs(t - 3.5) < .01) { br.Do("stand"); told.Clear(); }
                if (what == "told to stand" && (Math.Abs(t - 4) < .01 || Math.Abs(t - 20) < .01)) br.Do("headset");
            }
            var got = string.Join("; ", told);
            Console.WriteLine("     in words: " + br.You.Lately(br.Now, 99));
            Ok(want == "-" ? !got.Contains("patted") : want == "" ? !got.Contains("you ") : got.Contains(want), $"{what}: {got}");
        }
        float S(double t, double f) => (float)Math.Sin(2 * Math.PI * t * f);
        See("standing still", (s, t) => { }, "");
        See("waving", (s, t) => (s.M[42], s.M[43], s.M[44], s.M[45]) = (.75f, .2f, .9f, .35f + .35f * S(t, 1.6)), "you waved", 3);
        See("nodding", (s, t) => s.M[12] = .5f * S(t, 1.5), "you nodded");
        See("shaking head", (s, t) => s.M[14] = .6f * S(t, 1.5), "you shook your head");
        See("hand held out", (s, t) => (s.M[42], s.M[43], s.M[44], s.M[45]) = (.45f, -.5f, .6f, .6f), "you held a hand out", .9f);
        See("standing close", (s, t) => { }, "", .6f);
        See("a hand past the face", (s, t) => { if (t % 2 < .3) (s.M[42], s.M[43], s.M[44], s.M[45]) = (.6f, -.6f, .3f, .4f); }, "-", .75f);
        See("crouching", (s, t) => { s.Hips.Y = .45f; s.M[15] = s.M[23] = -.6f; s.M[18] = s.M[26] = -.5f; }, "you went low");
        See("told to stand", (s, t) => { if (t > 12 && t < 12.4) return; s.Hips.Y = .45f; s.M[15] = s.M[23] = -.6f; s.M[18] = s.M[26] = -.5f; }, "");
        See("jumping", (s, t) => { }, "you jumped", 1.4f, t => t < .6 ? (float)(3 * t - 4.9 * t * t) : 0);
        {
            var br = new Brain(); br.Appear(new Vector3(0, 0, 3), 180); br.You = new Seen { Actor = 1 };
            var you = new Skeleton { Hips = new Vector3(0, .955f, 0) };
            float low = 0, end = 0;
            for (int i = 0; i < 1500; i++)
            {
                double t = i * .02;
                if (i % 5 == 0)
                    br.You.Take(t < 20 ? You(you, new Vector3(0, -(float)(t * 15 % 90), 0), 0)[..80] : You(you, new Vector3(5, 0, 0), 0), br.Now);
                br.Tick(.02f);
                low = Math.Min(low, br.Root.Y); end = Vector3.Distance(br.Root, new Vector3(5, 0, 0));
            }
            Ok(low > -.3f && end < 3, $"while they load: lowest I went {low:0.00} m, then {end:0.0} m from them");
        }
        {
            var c = new List<Vector3>();
            void Box(float x0, float y0, float z0, float x1, float y1, float z1)
            {
                Vector3 P(int i) => new((i & 1) != 0 ? x1 : x0, (i & 2) != 0 ? y1 : y0, (i & 4) != 0 ? z1 : z0);
                foreach (int i in new[] { 0, 1, 3, 0, 3, 2, 4, 5, 7, 4, 7, 6, 0, 1, 5, 0, 5, 4, 2, 3, 7, 2, 7, 6, 0, 2, 6, 0, 6, 4, 1, 3, 7, 1, 7, 5 })
                    c.Add(P(i));
            }
            Box(-10, -.2f, -10, 10, 0, 10); Box(-10, 0, 2, 3, 3, 2.2f);
            for (int i = 1; i <= 3; i++) Box(5 + i * .4f, 0, -2, i == 3 ? 9 : 5.4f + i * .4f, i * .2f, 2);
            var g = new Ground(c);
            Ok(g.Floor(new Vector3(0, .3f, 0)) is float f0 && Math.Abs(f0) < .001f && Math.Abs(g.Floor(new Vector3(8, .5f, 0)).Value - .6f) < .001f && g.Floor(new Vector3(50, 0, 0)) == null, "floors found");
            Ok(g.Free(new Vector3(0, 1, 0), new Vector3(0, 1, 4)) is > .49f and < .51f && g.Free(new Vector3(4, 1, 0), new Vector3(4, 1, 4)) == 1, "sees the wall, and past its end");
            var br = new Brain { Ground = g }; br.Appear(Vector3.Zero, 0); br.You = new Seen { Actor = 1 };
            var you = new Skeleton { Hips = new Vector3(0, .955f, 0) };
            float into = 0, high = 0; double slow = 0;
            Vector3 Way(double t) => t < 4 ? new(0, 0, 1) : t < 8 ? new((float)(t - 4) * 1.1f, 0, 1) : t < 11 ? new(4.4f, 0, 1 + (float)(t - 8)) : t < 15 ? new(4.4f - (float)(t - 11) * 1.1f, 0, 4)
                : t < 19 ? new((float)(t - 15) * 1.1f, 0, 4) : t < 23 ? new(4.4f, 0, 4 - (float)(t - 19)) : new(Math.Min(8, 4.4f + (float)(t - 23)), t > 26 ? .6f : 0, 0);
            for (int i = 0; i < 1800; i++)
            {
                double t = i * .02;
                if (i % 5 == 0) br.You.Take(You(you, Way(t), 0), br.Now);
                var w = System.Diagnostics.Stopwatch.StartNew(); br.Tick(.02f); slow = Math.Max(slow, i > 100 ? w.Elapsed.TotalMilliseconds : 0);
                if (br.Root.X < 3) into = Math.Max(into, .24f - Math.Max(2 - br.Root.Z, br.Root.Z - 2.2f));
                high = Math.Max(high, br.Root.Y);
            }
            Ok(into < .02f, $"followed round the wall: {Math.Max(0, into) * 100:0.0} cm too near it, slowest moment {slow:0.0} ms");
            Ok(Math.Abs(br.Root.Y - .6f) < .05f && high < .65f && Vector3.Distance(br.Root, Way(99)) < 2.2f, $"up the steps: at {br.Root.X:0.0}, {br.Root.Y:0.00}, {br.Root.Z:0.0}");
        }
        if (File.Exists("home.solid"))
        {
            var g = Ground.Load("home.solid");
            var spots = new[] { new Vector3(-11.23f, .04f, 2.25f), new Vector3(-12.52f, .04f, 1.86f) };
            Ok(g.Floor(new Vector3(0, .1f, 4)) is float inside && Math.Abs(inside) < .05f, "Owner's home: patio floor at " + string.Join(", ", spots.Select(p => g.Floor(p)?.ToString("0.00") ?? "none")) + " where the game says 0.04; wall free by " + string.Join(", ", spots.Select(p => Vector3.Distance(p, g.Out(p)).ToString("0.00"))));
            var br = new Brain { Ground = g }; br.Appear(spots[0], 0); br.You = new Seen { Actor = 1 }; var told = new List<string>(); br.Tell = told.Add;
            var you = new Skeleton { Hips = new Vector3(0, .955f, 0) };
            float off = 0, wall = 0;
            for (int i = 0; i < 9000; i++)
            {
                if (i % 5 == 0) br.You.Take(You(you, spots[1], 73), br.Now);
                br.Tick(.02f);
                off = Math.Max(off, Math.Abs(br.Root.Y - .04f)); wall = Math.Max(wall, Vector3.Distance(br.Root, g.Out(br.Root)));
            }
            Ok(off < .4f && wall < .05f, $"three minutes there: {told.Count(x => x.StartsWith("having"))} strolls, floor within {off:0.00} m, {wall * 100:0.0} cm into a wall");
        }
        last:
        if (File.Exists("home.things") && only is ("" or "own"))
        {
            var g = Ground.Load("home.solid"); var things = Thing.Load("home.things");
            var br = new Brain { Ground = g, Things = things }; var pen = new Vector3(0, .01f, 2); br.Appear(new Vector3(1.4f, 0, 2), 0); br.You = new Seen { Actor = 1 };
            var told = new List<string>(); br.Tell = told.Add; var you = new Skeleton { Hips = new Vector3(0, .955f, 0) };
            float bow = 0, wall = 0, far = 0, slip = 0, sharp = 0, back = 99, nose = 99; int off = 0; var last = new Vector3[2]; Vector3 h1 = default, h2 = default;
            bool drew = false;
            for (int i = 0; i < 12000; i++)
            {
                double t = i * .02;
                if (i % 5 == 0) br.You.Take(You(you, pen, 0), br.Now);
                if (i >= 10000) br.You.Spoke = br.Now;
                br.Tick(.02f);
                var lean = br.Me[B.Head] - br.Me[B.Hips]; float deg = MathF.Atan2(new Vector2(lean.X, lean.Z).Length(), lean.Y) * 57.3f;
                bow = Math.Max(bow, deg); wall = Math.Max(wall, Vector3.Distance(br.Root, g.Out(br.Root))); far = Math.Max(far, Vector3.Distance(br.Root, pen));
                if (Vector3.Distance(br.Root, pen) > 2.8f) off++;
                var head = br.Root + Vector3.Transform(br.Me[B.Head], Quaternion.CreateFromAxisAngle(Vector3.UnitY, br.Yaw * MathF.PI / 180));
                if (i > 60) sharp = Math.Max(sharp, ((head - h1) - (h1 - h2)).Length() / .0004f);
                (h1, h2) = (head, h1);
                if (i > 11000) back = Math.Min(back, Vector3.Distance(br.Root, pen));
                if (deg > 32 && !drew && i > 600) { drew = true; File.WriteAllText("bent.txt", string.Join(" ", Enumerable.Range(0, (int)B.Count).Select(b => { var p = br.Root + Vector3.Transform(br.Me[(B)b], Quaternion.CreateFromAxisAngle(Vector3.UnitY, br.Yaw * MathF.PI / 180)); return $"{p.X:0.000},{p.Y:0.000},{p.Z:0.000}"; }))); }
            }
            var seen = told.Where(x => x.StartsWith("going")).Select(x => x[17..]).ToList();
            Console.WriteLine($"     {things.Count} things; looked at: " + string.Join(", ", seen));
            Ok(seen.Count >= 4 && bow > 25 && bow < 75 && wall < .05f && far < 8.6f && sharp < 80  && back < 2.6f,
                $"four minutes on my own: {seen.Count} looks, bent down to {bow:0} deg, {off / 120f:0}% of the time off somewhere, up to {far:0.0} m away, {wall * 100:0.0} cm into a wall, head {sharp:0} m/s2, back to {back:0.0} m when called");
        }
        if (File.Exists("home.things") && only is ("" or "group"))
        {
            var g = Ground.Load("home.solid"); var pen = new Vector3(.67f, .02f, 6.59f); var you = new Skeleton { Hips = new Vector3(0, .955f, 0) };
            var us = Enumerable.Range(1, 12).Select(n => { var x = new Brain { Ground = g.Copy(), You = new Seen { Actor = 1 } }; if (n > 1) x.Apart(n); return x; }).ToArray();
            foreach (var x in us) x.Peers = us.Where(o => o != x).ToArray();
            float up = 0, down = 0, gap = 99; var low = new HashSet<(int, int)>(); int close = 0, count = 0; var from = us.Select(x => x.Root).ToArray();
            for (int i = 0; i < 4500; i++)
            {
                double t = i * .02;
                var at = t < 30 ? pen : t < 34 ? pen + new Vector3(0, (float)(t - 30) * 2, 0) : t < 50 ? pen + new Vector3(0, 8, 0) : t < 56 ? pen + new Vector3((float)(50 - t) * .86f, 8, (float)(t - 50) * .13f) : t < 60 ? pen + new Vector3(-5.16f, 8 - (float)(t - 56) * 2, .76f) : pen + new Vector3(-5.16f, 0, .76f);
                foreach (var x in us)
                {
                    if (i % 5 == 0) x.You.Take(You(you, at, 0), x.Now);
                    if (i == 5) x.Appear(at + Seen.Ahead(180 + Array.IndexOf(us, x) * 12 - 70) * 3, 0);
                    x.Tick(.02f);
                    if (i > 100 && low.Add((Array.IndexOf(us, x), (int)MathF.Round(x.Root.Y * 2)))) Console.WriteLine($"  t{t:0.0} number {Array.IndexOf(us, x) + 1} at {x.Root.X:0.00},{x.Root.Y:0.00},{x.Root.Z:0.00}, them at {at.X:0.0},{at.Y:0.0},{at.Z:0.0}");
                    if (i > 100) { up = Math.Max(up, x.Root.Y); down = Math.Min(down, x.Root.Y); }
                }
                if (t is > 20 and < 30 or > 80)
                    for (int m = 0; m < 12; m++)
                        for (int n = 0; n < m; n++)
                        {
                            float d = Vector2.Distance(new Vector2(us[m].Root.X, us[m].Root.Z), new Vector2(us[n].Root.X, us[n].Root.Z));
                            gap = Math.Min(gap, d); count++; if (d < .5f) close++;
                        }
            }
            Ok(up < .6f && down > -1.4f , $"twelve of us under somebody who flies: nobody higher than {up:0.00} m, lower than {down:0.00} m; far from them at the end " + string.Join(" ", us.Select(x => Vector3.Distance(x.Root, pen + new Vector3(-5.16f, 0, .76f)).ToString("0.0"))));
            Ok(close < count * .015 , $"room between us: closest {gap:0.00} m, too close {100f * close / count:0.0}% of the time");
        }
        if (only is "" or "group")
        {
            var us = Enumerable.Range(1, 12).Select(n => { var x = new Brain { You = new Seen { Actor = 1 } }; if (n > 1) x.Apart(n); return x; }).ToArray(); var you = new Skeleton { Hips = new Vector3(0, .955f, 0) };
            for (int k = 0; k < 2; k++) (you.M[33 + k * 9], you.M[34 + k * 9], you.M[36 + k * 9]) = (-.5f, .2f, .6f);
            foreach (var x in us) x.Peers = us.Where(o => o != x).ToArray();
            int at = 0, mid = 0, all = 0, who = 0;
            for (int i = 0; i < 6000; i++)
            {
                if (i % 250 == 200) { who = (who * 5 + 3) % 12; us[who].Talk(Enumerable.Repeat(.4f, 200).ToArray()); foreach (var x in us) if (x != us[who]) x.Attend(us[who], 4); }
                for (int n = 0; n < 12; n++)
                {
                    var x = us[n];
                    if (i % 5 == 0) x.You.Take(You(you, Vector3.Zero, 0), x.Now);
                    if (i == 5) { x.Appear(Seen.Ahead(n * 30) * 1.75f, n * 30 + 180); } if (i == 300) x.Do("sit");
                    x.Tick(.02f);
                    int off = Math.Abs(n - who); off = Math.Min(off, 12 - off);
                    if (i < 600 || off is 0 or 5 or 6) continue;
                    var look = Vector3.Transform(Vector3.Transform(Vector3.UnitZ, x.Me.Turn(B.Head)), Quaternion.CreateFromAxisAngle(Vector3.UnitY, x.Yaw * MathF.PI / 180));
                    float To(Vector3 p) { var d = p - x.Root; float a1 = (MathF.Atan2(look.X, look.Z) - MathF.Atan2(d.X, d.Z)) * 57.3f; return Math.Abs(a1 - 360 * MathF.Round(a1 / 360)); }
                    var side = us[who].Root - x.Root; if (Vector3.Dot(Vector3.Normalize(side), Seen.Ahead(x.Yaw)) < 0) continue;
                    all++; if (To(us[who].Root) < To(Vector3.Zero)) at++; else mid++;
                }
            }
            Ok(us.All(x => x.Doing == "sit"), "all twelve still sit");
            Ok(at > all * .75, $"talking among ourselves: {100f * at / all:0}% of the looks go to whoever talks, {100f * mid / all:0}% to the one in the middle");
        }
            if (File.Exists("cat.solid") && only is ("" or "trip"))
            {
                var g = Ground.Load("cat.solid"); var things = Thing.Load("cat.things");
                var at = File.ReadLines("cat.spawn").Select(l => l.Split('\t')).Select(x => new Vector3(float.Parse(x[1], CultureInfo.InvariantCulture), float.Parse(x[2], CultureInfo.InvariantCulture), float.Parse(x[3], CultureInfo.InvariantCulture))).First();
                at = g.Begin(new[] { at }, things) ?? at;
                var us = Enumerable.Range(1, 5).Select(n => new Brain { Ground = n == 1 ? g : g.Copy(), Things = things, You = Seen.Spot(), Free = true }).ToArray();
                int looks = 0, visits = 0, on = 0; var seen = new HashSet<string>(); float low = 99, high = -99, wide = 0;
                foreach (var (b, n) in us.Select((b, n) => (b, n)))
                {
                    b.Peers = us.Where(x => x != b).ToArray(); b.You.Stand(at, 0); b.Appear(b.Ground.Arrive(at, new[] { 2, 5, 8, 10, 12 }[n]), n * 137.5f);
                    b.Tell = s => { if (s.StartsWith("going to look")) looks++; if (s.StartsWith("over to")) visits++; if (s.StartsWith("on to")) on++; };
                    b.Saw = t => { if (Memory.Words(t.Name) is string w) seen.Add(w); };
                }
                var spots = us.Select(b => 0.0).ToArray(); var most = new float[us.Length]; var first = us.Select(b => b.Root).ToArray(); var clock = System.Diagnostics.Stopwatch.StartNew(); double worst = 0;
                for (int i = 0; i < 4 * 60 * 50; i++)
                    for (int n = 0; n < us.Length; n++)
                    {
                        var b = us[n]; bool move = b.Now - spots[n] > 15 || Vector3.Distance(b.You.At, b.Root) > 12;
                        if (move) spots[n] = b.Now;
                        b.You.Stand(move ? b.Root : b.You.At, b.Now);
                        var one = System.Diagnostics.Stopwatch.StartNew(); b.Tick(.02f); most[n] = Math.Max(most[n], Vector3.Distance(b.Root, first[n])); worst = Math.Max(worst, one.Elapsed.TotalMilliseconds);
                        (low, high, wide) = (Math.Min(low, b.Root.Y), Math.Max(high, b.Root.Y), Math.Max(wide, Vector3.Distance(b.Root, at)));
                    }
                Ok(most.Min() > 2 && looks > 12 && visits > 3 && on > 1 && wide > 9 && low > at.Y - 6 && seen.Count > 3, $"four minutes at the Black Cat without anybody, in at {at.X:0.0} {at.Y:0.0} {at.Z:0.0}: {looks} looks, {visits} visits, {on} times on to somewhere else, up to {wide:0} m away (each at least {most.Min():0.0}), {low:0.0} to {high:0.0} m high; {clock.Elapsed.TotalMilliseconds / 60000:0.00} ms a tick, the longest {worst:0}; seen: {string.Join(", ", seen)}");
            }

        if (File.Exists("home.things") && only is ("" or "free" or "patio"))
        foreach (bool patio in new[] { false, true })
        {
            if (patio ? only == "free" : only == "patio") continue;
            var g = Ground.Load("home.solid"); var things = Thing.Load("home.things"); var pen = patio ? new Vector3(-15.77f, .04f, 3.02f) : new Vector3(0, .01f, 2); var you = new Skeleton { Hips = new Vector3(0, .955f, 0) };
            if (patio) { var part = g.Under(Ground.Off("home.off"), pen); Ok(part != null || g.Floor(pen) is float there && Math.Abs(there - pen.Y) < .1f, "the patio has a floor: " + (part?.Name ?? "always on, " + g.Floor(pen))); if (part != null) g = g.With(part); }
            for (int k = 0; k < 2; k++) (you.M[33 + k * 9], you.M[34 + k * 9], you.M[36 + k * 9]) = (-.5f, .2f, .6f);
            var told = new List<string>[12]; int face = 0, met = 0;
            var us = Enumerable.Range(1, 12).Select(n => { var x = new Brain { Ground = g.Copy(), Things = things, You = new Seen { Actor = 1 }, Free = true }; if (n > 1) x.Apart(n); var l = told[n - 1] = new List<string>(); x.Tell = l.Add; return x; }).ToArray();
            foreach (var x in us) x.Peers = us.Where(o => o != x).ToArray();
            float up = 0, down = 0, wall = 0, far = 0; var w = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 7500; i++)
                foreach (var x in us)
                {
                    if (i % 5 == 0) x.You.Take(You(you, pen, 0), x.Now);
                    if (i == 5) x.Appear(pen + Seen.Ahead(Array.IndexOf(us, x) * 30) * 2, 0);
                    x.Tick(.02f);
                    if (i > 100) { up = Math.Max(up, x.Root.Y); down = Math.Min(down, x.Root.Y); wall = Math.Max(wall, Vector3.Distance(x.Root, g.Out(x.Root))); far = Math.Max(far, Vector3.Distance(x.Root, pen)); }
                    if (i % 50 == 0 && x.Visits is Brain p) { met++; if (Vector3.Dot(Seen.Ahead(x.Yaw), Vector3.Normalize(p.Root - x.Root)) > .8f) face++; }
                }
            int visits = told.Sum(l => l.Count(t => t.StartsWith("over"))), looks = told.Sum(l => l.Count(t => t.StartsWith("going")));
            Ok(visits >= 8 && looks >= 25 && told.All(l => l.Any(t => t.StartsWith("over") || t.StartsWith("going"))) && face > met * .75 && up < .7f && down > -1.4f && wall < .3f,
                $"let loose{(patio ? " on the patio" : "")}: {looks} looks at things, {visits} visits, face to face {100 * face / Math.Max(1, met)}% of {met}, up to {far:0.0} m away, {down:0.00} to {up:0.00} m high, {wall * 100:0} cm into a wall; {w.Elapsed.TotalMilliseconds / 90000:0.00} ms a tick");
        }
        if (File.Exists("home.off") && only is ("" or "back"))
        {
            var pen = new Vector3(-16.64f, .04f, .4f); var g = Ground.Load("home.solid"); if (g.Under(Ground.Off("home.off"), pen) is { } off) g = g.With(off);
            var you = new Skeleton { Hips = new Vector3(0, .955f, 0) }; for (int k = 0; k < 2; k++) (you.M[33 + k * 9], you.M[34 + k * 9], you.M[36 + k * 9]) = (-.5f, .2f, .6f);
            var from = new List<Vector3> { new(-13.15f, .2f, -.1f), new(-.06f, .24f, 9.14f), new(-.18f, .27f, 8.97f) };
            for (float x = -20; x < 5; x += 1.7f) for (float z = -4; z < 11; z += 1.7f)
                if (g.Floor(new Vector3(x, .1f, z), .3f, .5f) is float y && Vector3.Distance(g.Out(new Vector3(x, y, z)), new Vector3(x, y, z)) < .01f) from.Add(new Vector3(x, y, z));
            var late = new List<string>(); double slowest = 0;
            foreach (var p in from)
            {
                var br = new Brain { Ground = g.Copy(), You = new Seen { Actor = 1 } }; br.Root = p; int i = 0;
                for (; i < 1750; i++)
                {
                    if (i % 5 == 0) br.You.Take(You(you, pen, 0), br.Now);
                    if (i % 20 == 0) br.Go = new Vector3(pen.X + 1.5f, br.Root.Y, pen.Z);
                    br.Tick(.02f);
                    if (Vector3.Distance(br.Root, pen) < 2) break;
                }
                slowest = Math.Max(slowest, i * .02); if (i == 1750) late.Add($"{p.X:0.0},{p.Y:0.0},{p.Z:0.0} got to {br.Root.X:0.0},{br.Root.Y:0.00},{br.Root.Z:0.0}");
            }
            Ok(late.Count == 0, $"called back from {from.Count} places: {late.Count} don't get there in 35 s, slowest {slowest:0} s: " + string.Join("; ", late.Take(30)));

            late.Clear(); var on = Ground.Off("home.off"); var home = Ground.Load("home.solid"); if (on.Find(p => p.Name.StartsWith("Portal_Patio_V4")) is { } v4) home = home.With(v4);
            var starts = new List<(Vector3 at, float yaw)>(); foreach (var z in new[] { 5.5f, 7.8f }) foreach (var x in new[] { -2.8f, .5f }) foreach (var yaw in new[] { 0f, 180f }) starts.Add((new Vector3(x, 0, z), yaw));
            System.Threading.Tasks.Parallel.ForEach(starts, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 3 }, st =>
            {
                var us = Enumerable.Range(1, 12).Select(n => { var x = new Brain { You = new Seen { Actor = 1 }, Free = true }; if (n > 1) x.Apart(n); return x; }).ToArray();
                foreach (var x in us) x.Peers = us.Where(o => o != x).ToArray();
                var to = new Vector3(-8.49f, 0, 1.84f); var log = new string[12]; var body = new Skeleton { Hips = new Vector3(0, .955f, 0) };
                for (int k = 0; k < 2; k++) (body.M[33 + k * 9], body.M[34 + k * 9], body.M[36 + k * 9]) = (-.5f, .2f, .6f);
                for (int i = 0; i < 3900; i++)
                    for (int n = 0; n < 12; n++)
                    {
                        var x = us[n]; float walk = Math.Clamp((i - 1400) / 400f, 0, 1);
                        if (i % 5 == 0) x.You.Take(You(body, Vector3.Lerp(st.at, to, walk), st.yaw), x.Now);
                        if (i == 5) x.Appear(st.at + Seen.Ahead(st.yaw + (n == 0 ? 0 : ((n + 1) % 2 == 0 ? 1 : -1) * (n + 1) / 2 * 17)) * (3.4f + (n == 0 ? 0 : (n + 1) % 3 * .5f)), st.yaw + 180);
                        if (i == 30) x.Ground = home.Copy();
                        if (i == 1400) { x.Free = false; x.Leave(); log[n] = $"{x.Root.X:0.00},{x.Root.Y:0.00},{x.Root.Z:0.00}"; }
                        x.Tick(.02f);
                    }
                lock (late) for (int n = 0; n < 12; n++) if (Vector3.Distance(us[n].Root, to) > 6) late.Add($"from {st.at.X},{st.at.Z},{st.yaw} number {n + 1} was at {log[n]} is at {us[n].Root.X:0.00},{us[n].Root.Y:0.00},{us[n].Root.Z:0.00}");
            });
            Ok(late.Count == 0, $"twelve called over from {starts.Count} places: {late.Count} still behind after 50 s: " + string.Join("; ", late));
        }
        Console.WriteLine(bad == 0 ? "ALL OK" : bad + " WRONG");
    }
}
