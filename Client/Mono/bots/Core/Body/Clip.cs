// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;

namespace NebulaLocal.Core
{
    public sealed class Curve
    {
        public struct Key
        {
            public float At, Value, In, Out, InWeight, OutWeight;
            public int Weighted;
        }

        public readonly List<Key> Keys = new();

        public float this[float t]
        {
            get
            {
                int last = Keys.Count - 1;
                if (last < 0)
                    return 0;
                if (!(t > Keys[0].At))
                    return Keys[0].Value;
                if (t >= Keys[last].At)
                    return Keys[last].Value;
                int low = 0, high = last;
                while (high - low > 1)
                {
                    int mid = (low + high) / 2;
                    if (Keys[mid].At <= t)
                        low = mid;
                    else
                        high = mid;
                }

                return Between(Keys[low], Keys[high], t);
            }
        }

        private static float Between(Key a, Key b, float t)
        {
            float wide = b.At - a.At;
            if (wide <= 0 || !Sys.IsFinite(a.Out) || !Sys.IsFinite(b.In))
                return a.Value;
            double x = (t - a.At) / wide;
            double w0 = (a.Weighted & 2) != 0 ? Sys.Clamp(a.OutWeight, 0, 1) : 1 / 3.0;
            double w1 = (b.Weighted & 1) != 0 ? Sys.Clamp(b.InWeight, 0, 1) : 1 / 3.0;
            double s = x;
            if (((a.Weighted & 2) | (b.Weighted & 1)) != 0)
            {
                double low = 0, high = 1;
                for (int i = 0; i < 24; i++)
                {
                    s = (low + high) / 2;
                    if (Bend(0, w0, 1 - w1, 1, s) < x)
                        low = s;
                    else
                        high = s;
                }
            }

            return (float)Bend(a.Value, a.Value + a.Out * wide * w0, b.Value - b.In * wide * w1, b.Value, s);
        }

        private static double Bend(double a, double b, double c, double d, double s)
        {
            double r = 1 - s;
            return r * r * r * a + 3 * r * r * s * b + 3 * r * s * s * c + s * s * s * d;
        }
    }

    public sealed class Clip
    {
        private const int MostKeys = 4000000;
        private const float Far = 1.5f;
        private const float Most = 2;
        private const float Reach = 12;
        private const int Weight = 83, Facing = 89, Second = 94;

        private static readonly string[] Names = Trunk().Concat(Legs("Left")).Concat(Legs("Right"))
            .Concat(Arms("Left")).Concat(Arms("Right")).ToArray();

        private static IEnumerable<string> Trunk() => new[] { "Spine", "Chest", "UpperChest" }
            .SelectMany(b => new[] { b + " Front-Back", b + " Left-Right", b + " Twist Left-Right" })
            .Concat(new[] { "Neck", "Head" }
                .SelectMany(b => new[] { b + " Nod Down-Up", b + " Tilt Left-Right", b + " Turn Left-Right" }));

        private static IEnumerable<string> Legs(string s) => new[]
        {
            "Upper Leg Front-Back", "Upper Leg In-Out", "Upper Leg Twist In-Out", "Lower Leg Stretch",
            "Lower Leg Twist In-Out", "Foot Up-Down", "Foot Twist In-Out", "Toes Up-Down"
        }.Select(n => s + " " + n);

        private static IEnumerable<string> Arms(string s) => new[]
        {
            "Shoulder Down-Up", "Shoulder Front-Back", "Arm Down-Up", "Arm Front-Back", "Arm Twist In-Out",
            "Forearm Stretch", "Forearm Twist In-Out", "Hand Down-Up", "Hand In-Out"
        }.Select(n => s + " " + n);

        private static readonly string[] Roots =
            { "RootT.x", "RootT.y", "RootT.z", "RootQ.x", "RootQ.y", "RootQ.z", "RootQ.w" };

        public string Name = "";
        public float Seconds;
        public bool Still => Seconds <= 0.01f;
        public int Joints => _joints.Count(c => c != null);
        public bool Closed { get; private set; }

        public bool Placed => _root.Take(3).All(c => c != null);
        public bool Turned => _root.Skip(3).All(c => c != null);

        private readonly Curve[] _joints = new Curve[Names.Length], _root = new Curve[Roots.Length];
        private float _from, _offX, _offZ, _driftX, _driftZ, _level;
        private double _yaw;
        private bool _mirror;

        public static Clip Load(string file)
        {
            using var r = new StreamReader(file);
            return Read(r, Path.GetFileNameWithoutExtension(file));
        }

        public static Clip Read(TextReader r, string name)
        {
            var first = r.ReadLine();
            if (first == null || !first.TrimStart('\uFEFF').StartsWith("%YAML", StringComparison.Ordinal))
                throw new InvalidDataException(
                    "it isn't saved as text. In Unity, set Project Settings > Editor > Asset Serialization to Force Text");
            Dictionary<string, Curve> played = new(), edited = new(), into = null;
            var set = new Dictionary<string, float>();
            string part = "", l;
            Curve c = null;
            var k = new Curve.Key();
            bool open = false, clip = false;
            int keys = 0, bones = 0;
            void Close()
            {
                if (open && c != null && Sys.IsFinite(k.At) && Sys.IsFinite(k.Value))
                    c.Keys.Add(k);
                open = false;
            }

            while ((l = r.ReadLine()) != null)
            {
                if (l.StartsWith("--- ", StringComparison.Ordinal))
                {
                    if (clip)
                        break;
                    continue;
                }

                if (l.StartsWith("AnimationClip:", StringComparison.Ordinal))
                    clip = true;
                if (!clip)
                    continue;
                if (l.Length > 4 && l[0] == ' ' && l[1] == ' ' && l[2] == 'm' && l[3] == '_')
                {
                    Close();
                    c = null;
                    part = l.Substring(2, Math.Max(0, l.IndexOf(':') - 2));
                    into = part == "m_FloatCurves" ? played : part == "m_EditorCurves" ? edited : null;
                    continue;
                }

                if (part == "m_AnimationClipSettings")
                {
                    if (Split(l, out var s, out var v) && Number(v, out var f))
                        set[s] = f;
                    continue;
                }

                if (into == null)
                {
                    if (part is "m_RotationCurves" or "m_EulerCurves" or "m_CompressedRotationCurves" && l.StartsWith("  - ", StringComparison.Ordinal))
                        bones++;
                    continue;
                }

                if (!Split(l, out var key, out var value))
                    continue;
                if (l.StartsWith("  - ", StringComparison.Ordinal))
                {
                    Close();
                    c = new Curve();
                }

                if (c == null)
                    continue;
                switch (key)
                {
                    case "time":
                        Close();
                        if (++keys > MostKeys)
                            throw new InvalidDataException("it has too many keys");
                        open = Number(value, out var at);
                        k = new Curve.Key { At = at };
                        break;
                    case "value": Number(value, out k.Value); break;
                    case "inSlope": Number(value, out k.In); break;
                    case "outSlope": Number(value, out k.Out); break;
                    case "inWeight": Number(value, out k.InWeight); break;
                    case "outWeight": Number(value, out k.OutWeight); break;
                    case "weightedMode": int.TryParse(value, out k.Weighted); break;
                    case "attribute":
                        Close();
                        if (c.Keys.Count > 0)
                            into[value.Trim('\'', '"')] = c;
                        break;
                    case "path" when value != "":
                        foreach (var x in into.Where(x => x.Value == c).ToList())
                            into.Remove(x.Key);
                        break;
                }
            }

            if (!clip)
                throw new InvalidDataException("there's no animation in it");
            var t = new Clip { Name = name };
            Curve Of(string n) => played.TryGetValue(n, out var x) || edited.TryGetValue(n, out x) ? x : null;
            for (int i = 0; i < Names.Length; i++)
                t._joints[i] = Of(Names[i]);
            for (int i = 0; i < Roots.Length; i++)
                t._root[i] = Of(Roots[i]);
            if (t.Joints == 0 && !t.Placed && !t.Turned)
                throw new InvalidDataException(
                    bones > 0
                        ? "it moves bones by name. In Unity, set the model's Rig to Humanoid and copy the clip out again"
                        : "it doesn't move a body. It may be for a face, fingers or an object");
            t.Begin(set);
            return t;
        }

        private static bool Split(string l, out string key, out string value)
        {
            key = value = "";
            int from = 0;
            while (from < l.Length && (l[from] == ' ' || l[from] == '-'))
                from++;
            int colon = l.IndexOf(':', from);
            if (colon < 0)
                return false;
            key = l.Substring(from, colon - from);
            value = l.Substring(colon + 1).Trim();
            return true;
        }

        private static bool Number(string s, out float v)
        {
            if (float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                return true;
            if (s.IndexOf("inf", StringComparison.OrdinalIgnoreCase) < 0)
                return false;
            v = s[0] == '-' ? float.NegativeInfinity : float.PositiveInfinity;
            return true;
        }

        private void Begin(Dictionary<string, float> set)
        {
            float Of(string n) => set.TryGetValue(n, out var v) && Sys.IsFinite(v) ? v : 0;
            var all = _joints.Concat(_root).Where(c => c != null).ToList();
            float end = all.Max(c => c.Keys[c.Keys.Count - 1].At);
            _from = Math.Max(0, Of("m_StartTime"));
            float stop = Of("m_StopTime");
            if (stop <= _from || stop > end + 1)
                stop = end;
            Seconds = Math.Max(0, stop - _from);
            _mirror = Of("m_Mirror") != 0;
            _level = Sys.Clamp(Of("m_Level"), -3, 3);
            _yaw = Of("m_OrientationOffsetY") * Math.PI / 360;
            if (Turned && Of("m_KeepOriginalOrientation") == 0)
            {
                Turn(_from, out double x, out double y, out double z, out double w);
                double ahead = 1 - 2 * (x * x + y * y), side = 2 * (x * z + w * y);
                if (ahead * ahead + side * side > 0.25)
                    _yaw -= Math.Atan2(side, ahead) / 2;
            }

            Closed = _joints.Where(c => c != null).Sum(c => Math.Pow(c[stop] - c[_from], 2)) < 0.5;
            if (!Placed)
                return;
            float x0 = _root[0][_from], z0 = _root[2][_from], dx = _root[0][stop] - x0, dz = _root[2][stop] - z0;
            if (x0 * x0 + z0 * z0 > 1)
                (_offX, _offZ) = (x0, z0);
            if (dx * dx + dz * dz > Far * Far)
                (_driftX, _driftZ) = (dx, dz);
        }

        private void Turn(float t, out double x, out double y, out double z, out double w)
        {
            x = _root[3][t];
            y = _root[4][t];
            z = _root[5][t];
            w = _root[6][t];
            double n = Math.Sqrt(x * x + y * y + z * z + w * w);
            if (n < 1e-4)
            {
                x = y = z = 0;
                w = n = 1;
            }

            x /= n;
            y /= n;
            z /= n;
            w /= n;
        }

        public void Put(byte[] packet, Pose p, double seconds, float strength)
        {
            if (packet.Length < Pose.Bytes || strength <= 0)
                return;
            float t = _from + (float)Sys.Clamp(seconds, 0, Seconds);
            p.Read(packet);
            if (_mirror)
                p.Swap();
            for (int i = 0; i < _joints.Length; i++)
                if (_joints[i] != null)
                    p.At[i] += (Sys.Clamp(_joints[i][t], -Most, Most) - p.At[i]) * strength;
            if (_mirror)
                p.Swap();
            p.Write(packet, true, Most);

            double ys = Math.Sin(_yaw), yc = Math.Cos(_yaw), flip = _mirror ? -1 : 1;
            if (Placed)
            {
                float part = Seconds > 0 ? (t - _from) / Seconds : 0;
                double x = _root[0][t] - _offX - _driftX * part, z = _root[2][t] - _offZ - _driftZ * part;
                double c = yc * yc - ys * ys, s = 2 * ys * yc;
                Move(packet, 0, flip * (x * c + z * s), strength);
                Move(packet, 2, _root[1][t] + _level, strength);
                Move(packet, 4, z * c - x * s, strength);
            }

            if (!Turned)
                return;
            Turn(t, out double qx, out double qy, out double qz, out double qw);
            double rx = yc * qx + ys * qz, ry = yc * qy + ys * qw, rz = yc * qz - ys * qx, rw = yc * qw - ys * qy;
            ry *= flip;
            rz *= flip;
            var was = PoseReader.Unpack(packet, Facing);
            double near = was.x * rx + was.y * ry + was.z * rz + was.w * rw < 0 ? -strength : strength, rest = 1 - strength;
            double nx = was.x * rest + rx * near, ny = was.y * rest + ry * near, nz = was.z * rest + rz * near,
                nw = was.w * rest + rw * near, size = Math.Sqrt(nx * nx + ny * ny + nz * nz + nw * nw);
            if (size > 1e-4)
                PoseReader.Pack(
                    packet, Facing,
                    new Types.Quat((float)(nx / size), (float)(ny / size), (float)(nz / size), (float)(nw / size)));
        }

        private static void Move(byte[] b, int axis, double to, float strength)
        {
            float was = Pose.Half(b, Weight + axis), by = ((float)Sys.Clamp(to, -Reach, Reach) - was) * strength;
            Pose.Half(b, Weight + axis, was + by);
            Pose.Half(b, Second + axis, Pose.Half(b, Second + axis) + by);
        }
    }

    public sealed class ClipWay
    {
        public bool Loop = true;
        public double Speed = 1, Strength = 1, Gap;
        public bool Fit = true;
        public double Wait = 0.25;
    }

    public sealed partial class Acting
    {
        private const double Fade = 0.4;
        public Clip Clip;
        public bool Loop;
        public Beat Beat;
        public double Wait;
        public double Gap, Until;

        public double Whole(int bots) => Until + Math.Max(0, bots - 1) * Gap + Fade * Speed;

        public bool Through(double now, int bots) => Beat == null ? Moved(now) >= Whole(bots)
            : Beat.At(now - Wait - Beat.Track.Later) >= Beat.Until + Math.Max(0, bots - 1) * Gap + Fade * Speed;

        public void Put(byte[] packet, Pose p, double now, int row)
        {
            if (Beat != null)
            {
                double at = Beat.At(now - Wait - Beat.Track.Later) - row * Gap, until = Beat.Until;
                if (at < 0)
                    return;
                double most = Math.Min(1, at / Speed / Fade);
                if (at >= until && !Clip.Still)
                {
                    most = Math.Min(most, 1 - (at - until) / Speed / Fade);
                    at = until - 1e-4;
                }

                Beat.Put(packet, p, at, (float)(Sys.Clamp(most, 0, 1) * Sys.Clamp(Strength, 0, 1)));
                return;
            }

            double t = Moved(now) - row * Gap;
            if (t < 0)
                return;
            double strong = Math.Min(1, t / Speed / Fade);
            if (Clip.Still)
                t = 0;
            else if (Loop || t < Until)
                t %= Clip.Seconds;
            else
            {
                strong = Math.Min(strong, 1 - (t - Until) / Speed / Fade);
                t = Clip.Seconds;
            }

            Clip.Put(packet, p, t, (float)(Sys.Clamp(strong, 0, 1) * Sys.Clamp(Strength, 0, 1)));
        }
    }

    public sealed partial class BotManager
    {
        private Timer _clipEnds;

        public Clip Moving => _acting?.Clip;

        public void PlayClip(Clip c, ClipWay way, Track song = null)
        {
            var was = _acting;
            if (c == null && was?.Clip == null)
                return;
            if (c != null)
                PlayTape(null, null);
            double now = LocalBot.Now;
            var beat = c == null || song == null ? null : new Beat(song, c);
            var voice = beat == null ? null : new Backing(this, beat);
            Suit(beat, voice, way);
            _acting = c == null ? null : Begun(c, way, beat, now, now, 0);
            SetRates();
            if (voice != null)
                Speak(voice);
            _clipEnds?.Dispose();
            _clipEnds = c == null || c.Still ? null : new Timer(_ => EndClip(), null, 250, 250);
        }

        public void TuneClip(ClipWay way)
        {
            var a = _acting;
            double now = LocalBot.Now;
            if (a?.Clip == null)
                return;
            Suit(a.Beat, _speech as Backing, way);
            _acting = Begun(a.Clip, way, a.Beat, a.Since, now, a.Moved(now));
            SetRates();
        }

        private static void Suit(Beat beat, Backing voice, ClipWay way)
        {
            if (beat == null)
                return;
            beat.Fit(way.Fit);
            beat.Loop(way.Loop);
            if (voice?.Beat == beat)
                voice.Speed = (float)Sys.Clamp(way.Speed, Tempo.Slowest, Tempo.Fastest);
        }

        private static Acting Begun(Clip c, ClipWay way, Beat beat, double since, double now, double done) => new()
        {
            What = "anim",
            Clip = c,
            Loop = way.Loop,
            Beat = beat,
            Wait = Sys.Clamp(way.Wait, 0, 1),
            Speed = Sys.Clamp(way.Speed, beat == null ? 0.1 : Tempo.Slowest, 4),
            Strength = way.Strength,
            Gap = Sys.Clamp(way.Gap, 0, 10),
            Until = (Math.Floor(done / Math.Max(0.01, c.Seconds)) + 1) * c.Seconds,
            Since = since,
            Changed = now,
            Done = done
        };

        private void EndClip()
        {
            var a = _acting;
            if (a?.Clip == null)
            {
                _clipEnds?.Dispose();
                return;
            }

            if (a.Loop || a.Clip.Still || _acting != a || !a.Through(LocalBot.Now, InRoom().Count))
                return;
            _acting = null;
            SetRates();
        }
    }
}
