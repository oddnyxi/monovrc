// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using NebulaLocal.Core;

namespace MonoVRC
{
    static partial class Pages
    {
        static Person cameraPerson;
        static readonly CameraPlan cameraOptions = ManualDefaults();
        static CameraPlan ManualDefaults()
        {
            var plan = new CameraPlan { Shape = Array.IndexOf(CameraPlan.Shapes,"manual"),
                Face = Array.IndexOf(CameraPlan.Faces,"fixed") };
            plan.Values[1]=0; plan.Values[6]=2;
            return plan;
        }
        static readonly string[] cameraLabels = { "Radius (m)", "Orbit RPM", "Height (m)", "Phase (degrees)",
            "Spacing (0 = even)", "Move X (m)", "Move Z (m)", "Yaw", "Pitch", "Roll", "Spin (degrees/s)" };
        static bool cameraLive;
        internal static void OpenBotCameras(Person p)
        {
            if (Menu.Open) Menu.Go(()=>BotCamerasFor(p));
            else Menu.Jump(()=>BotCamerasFor(p));
        }
        static void CameraEntry(Person p)
        {
            Menu.Into("Bot\ncameras","orbit",()=>BotCamerasFor(p));
        }
        static void BotCamerasFor(Person p)
        {
            if (cameraPerson != p) { cameraPerson = p; cameraLive=false; later.Remove("cameras"); }
            BotCameras();
        }
        static void BotCameraTargets()
        {
            Menu.Title("Camera target");
            Menu.Watch(()=>People.All.Count);
            if (!Bots.Allowed) return;
            Menu.Tile("Despawn all","stop",()=>CameraSend(false));
            foreach (var person in People.All.Where(x=>x.Here).OrderBy(People.Distance).ToList())
            {
                var p=person;
                Menu.Row(p.Name,"#"+p.Id,Paint.Rank(p.Rank),()=>Menu.Go(()=>BotCamerasFor(p)));
            }
        }
        static void CameraSend(bool on)
        {
            later.Remove("cameras");
            var p=cameraPerson;
            if (on && (p==null || !p.Here || !People.All.Contains(p)))
            { cameraLive=false; Toast.Say("Select a player in this world"); return; }
            var room=People.Room();
            if (room=="") { Toast.Say("Join a world first"); return; }
            var c=cameraOptions;
            var args=new List<object> { "on",on,"target",on?p.Id.ToString():"","room",room,
                "shape",CameraPlan.Shapes[c.Shape],"face",CameraPlan.Faces[c.Face] };
            for(int i=0;i<CameraPlan.Keys.Length;i++) { args.Add(CameraPlan.Keys[i]); args.Add(c.Values[i]); }
            cameraLive=Bots.Send("cameras",args.ToArray()) && on;
        }
        static void CameraEdited()
        {
            if (cameraLive) Soon("cameras",()=>CameraSend(true));
        }
        static void BotCameras()
        {
            var c=cameraOptions;
            var p=cameraPerson;
            Menu.Title("Bot cameras");
            Menu.Line(()=>"Target   "+(p!=null && People.All.Contains(p)?p.Name:"Left"));
            Menu.Info("Manual places all indicators at one offset. Choose a path to spread them out.");
            if (!Bots.Allowed) return;
            Menu.Tile("Spawn / apply\n1 per bot","power",()=>CameraSend(true));
            Menu.Tile("Despawn all","stop",()=>CameraSend(false));
            Menu.Tile("Reverse","orbit",()=>{ c.Values[1]*=-1; CameraEdited(); Menu.Refresh(); });
            Menu.Tile("Reset","respawn",()=>{
                var d=ManualDefaults(); c.Shape=d.Shape; c.Face=d.Face; c.Values=d.Values; CameraEdited(); Menu.Refresh();
            });
            Menu.Toggle("Check my\nposes","target",()=>CameraCheck.Enabled,v=>CameraCheck.Enabled=v);
            if (CameraCheck.Enabled) Menu.Line(()=>CameraCheck.Status);
            Menu.Head("Orbit path");
            for (int i=0;i<CameraPlan.Shapes.Length;i++)
            {
                int k=i;
                Menu.Pick(CameraPlan.Shapes[k],"orbit",c.Shape==k,()=>
                {
                    if (CameraPlan.Shapes[k]=="manual")
                    {
                        c.Values[1]=0; c.Values[10]=0; c.Face=Array.IndexOf(CameraPlan.Faces,"fixed");
                    }
                    else if (CameraPlan.Shapes[c.Shape]=="manual")
                    {
                        c.Values[1]=6; c.Values[5]=0; c.Values[6]=0; c.Face=0;
                    }
                    c.Shape=k; CameraEdited(); Menu.Refresh();
                });
            }
            bool manual=CameraPlan.Shapes[c.Shape]=="manual";
            if (!manual)
            {
            Menu.Head("Facing");
            for (int i=0;i<CameraPlan.Faces.Length;i++)
            {
                int k=i;
                Menu.Pick(CameraPlan.Faces[k],"target",c.Face==k,()=>{ c.Face=k; CameraEdited(); Menu.Refresh(); });
            }
            }
            Menu.Head("Move and rotate");
            for (int i=0;i<CameraPlan.Keys.Length;i++)
            {
                int k=i;
                if (manual && (k==0 || k==1 || k==3 || k==4 || k==10)) continue;
                Menu.Slide(cameraLabels[k],CameraPlan.Min[k],CameraPlan.Max[k],()=>c.Values[k],
                    x=>x.ToString("0.0"),x=>{c.Values[k]=Tenth(x);CameraEdited();});
            }
        }
    }
}
