// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Linq;
using System.Text.Json;

namespace NebulaLocal.Core
{
    public sealed class CameraPlan
    {
        public static readonly string[] Shapes = { "ring", "star", "sphere", "heart", "figure8", "manual" };
        public static readonly string[] Faces = { "in", "out", "tangent", "fixed" };
        public static readonly string[] Keys = { "radius","rpm","height","phase","spacing","x","z","yaw","pitch","roll","spin" };
        public static readonly float[] Min = { .3f,-60,-5,-360,0,-10,-10,-180,-90,-180,-180 };
        public static readonly float[] Max = { 15,60,15,360,360,10,10,180,90,180,180 };
        public static readonly float[] Defaults = { 2,6,1.6f,0,0,0,0,0,0,0,0 };
        public float[] Values = (float[])Defaults.Clone();
        public int Shape, Face;
    }

    public sealed partial class BotManager
    {
        private void CameraCommand(JsonElement j)
        {
            if (!Dialect.Calls) { Warn("Native camera controls require the 2022 client"); return; }
            string room=Str(j,"room");
            var selected=InRoom(j).Where(b=>room=="" || b.Room==room).ToArray();
            if (selected.Length==0) { Warn("No selected bots in this room"); return; }
            if (!Bool(j,"on"))
            {
                foreach (var b in selected) b.SetCamera(null);
                Log("panel","info","Cameras off for "+selected.Length+" bots");
                return;
            }
            string target = Str(j,"target");
            var p = new CameraPlan();
            int shape = Array.IndexOf(CameraPlan.Shapes, Str(j,"shape"));
            int face = Array.IndexOf(CameraPlan.Faces, Str(j,"face"));
            p.Shape = Math.Max(0,shape); p.Face = Math.Max(0,face);
            for (int i=0; i<CameraPlan.Keys.Length; i++)
            {
                if (!j.TryGetProperty(CameraPlan.Keys[i],out var v)) continue;
                double n = v.ValueKind == JsonValueKind.Number ? v.GetDouble() : double.NaN;
                p.Values[i] = (float)n;
            }
            if (target=="") { Warn("Select a camera target"); return; }
            bool found=false;
            foreach (var group in selected.GroupBy(b=>b.Room))
            {
                var bots=group.OrderBy(b=>b.Actor).ToArray();
                var owned=InRoom().FirstOrDefault(b=>b.Room==group.Key && (b.UserId==target || b.Actor.ToString()==target));
                int actor=owned?.Actor ?? bots.SelectMany(b=>b.Players)
                    .Where(x=>x.UserId==target || x.Actor.ToString()==target).Select(x=>x.Actor).FirstOrDefault();
                if (actor<=0) continue;
                found=true;
                double start=bots[0].CameraStart(actor,LocalBot.Now);
                for (int i=0;i<bots.Length;i++) bots[i].SetCamera(p,actor,i,bots.Length,start,owned);
                Log("panel","info","Camera orbit around actor "+actor+" for "+bots.Length+" bots");
            }
            if (!found) Warn("Select a player present in the bots' room");
        }
    }
}
