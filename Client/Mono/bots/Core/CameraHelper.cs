// SPDX-License-Identifier: GPL-3.0-only
using System;
using NebulaLocal.Types;

namespace NebulaLocal.Core
{
    public static class CameraHelper
    {
        public const string Indicator = "UserCameraIndicator/Indicator";
        public struct TransformSample
        {
            public Vec3 Position;
            public Quat Rotation;
        }

        public static Rpc Visibility(int actor, bool visible)
        {
            if (actor <= 0) throw new ArgumentOutOfRangeException(nameof(actor));
            return new Rpc(Rpc.View(checked(actor * PoseReader.Scale + 1)) + Indicator,
                "ChangeVisibility",8,7,visible);
        }

        public static bool TryReadMovement(int actor, byte[] data, out TransformSample first, out TransformSample second)
        {
            first=second=default;
            if (data==null || data.Length<62 || !PoseReader.ViewId(data,actor,out var part) ||
                part!=1 || PoseReader.Find(data)!=21) return false;
            var a=PoseReader.Read(data,21);
            var b=PoseReader.Read(data,39);
            first=new TransformSample { Position=a.Item1, Rotation=a.Item2 };
            second=new TransformSample { Position=b.Item1, Rotation=b.Item2 };
            return true;
        }

        const double Rad = Math.PI/180;
        static Vec3 V(double x,double y,double z) => new Vec3((float)x,(float)y,(float)z);
        static Vec3 Tip(int i)
        {
            double r=i%2==0 ? 1 : .43, a=i*Math.PI/5;
            return V(Math.Sin(a)*r,0,Math.Cos(a)*r);
        }
        static Vec3 Path(int shape,double a)
        {
            double s=Math.Sin(a), c=Math.Cos(a);
            switch (shape)
            {
                case 1:
                    double u=a*5/Math.PI;
                    int k=(int)Math.Floor(u);
                    return Tip(k)+(Tip(k+1)-Tip(k))*(float)(u-k);
                case 2:
                    double lat=1.22*Math.Sin(2*a);
                    return V(s*Math.Cos(lat),Math.Sin(lat),c*Math.Cos(lat));
                case 3:
                    return V(s*s*s,(13*c-5*Math.Cos(2*a)-2*Math.Cos(3*a)-Math.Cos(4*a))/16,.15*c);
                case 4: return V(s,.32*c,s*c);
                default: return V(s,0,c);
            }
        }
        static Quat Mul(Quat a,Quat b) => new Quat(
            a.w*b.x+a.x*b.w+a.y*b.z-a.z*b.y, a.w*b.y-a.x*b.z+a.y*b.w+a.z*b.x,
            a.w*b.z+a.x*b.y-a.y*b.x+a.z*b.w, a.w*b.w-a.x*b.x-a.y*b.y-a.z*b.z);
        static Quat Euler(double yaw,double pitch,double roll)
        {
            double x=pitch*Rad/2,z=roll*Rad/2;
            return Mul(Mul(Quat.Yaw((float)(yaw%360)),new Quat((float)Math.Sin(x),0,0,(float)Math.Cos(x))),
                new Quat(0,0,(float)Math.Sin(z),(float)Math.Cos(z)));
        }
        public static TransformSample Orbit(CameraPlan p,Vec3 origin,double seconds,int index,int count)
        {
            if (count<1 || index<0 || index>=count) throw new ArgumentOutOfRangeException(nameof(index));
            var v=p.Values;
            var center=origin+V(v[5],v[2],v[6]);
            if (CameraPlan.Shapes[p.Shape]=="manual")
                return new TransformSample { Position=center, Rotation=Euler(v[7],v[8],v[9]) };
            var aim=origin+V(0,1.45,0);
            double spacing=v[4]==0 ? 360.0/count : v[4];
            double phase=(seconds*v[1]*6+v[3]+spacing*index)%360;
            var trim=Euler(v[7]+seconds*v[10],v[8],v[9]);
            double a=phase*Rad;
            Vec3 pos=center+Path(p.Shape,a)*v[0];
            var d=aim-pos;
            if(p.Face==1) d=pos-aim;
            if(p.Face==2) d=(Path(p.Shape,a+.003)-Path(p.Shape,a-.003))*(v[1]<0?-1:1);
            if(p.Face==3 || d.Magnitude()<.0001f) d=V(0,0,1);
            var look=Euler(Math.Atan2(d.x,d.z)/Rad,-Math.Atan2(d.y,Math.Sqrt(d.x*d.x+d.z*d.z))/Rad,0);
            return new TransformSample { Position=pos,Rotation=Mul(look,trim) };
        }

        internal static void Put(byte[] frame,TransformSample pose)
        {
            var t=pose.Position;
            if (!(Math.Abs(t.x)<100000 && Math.Abs(t.y)<100000 && Math.Abs(t.z)<100000)) return;
            BitConverter.GetBytes(t.x).CopyTo(frame,21);
            BitConverter.GetBytes(t.y).CopyTo(frame,25);
            BitConverter.GetBytes(t.z).CopyTo(frame,29);
            PoseReader.Pack(frame,33,pose.Rotation);
        }
    }

    public sealed partial class LocalBot
    {
        private sealed class CameraState
        {
            internal CameraPlan Plan;
            internal int Target, Index, Count;
            internal double Start;
            internal LocalBot FollowBot;
        }
        private readonly System.Collections.Generic.Dictionary<int,Vec3> cameraCenters =
            new System.Collections.Generic.Dictionary<int,Vec3>();
        private volatile CameraState activeCamera;
        private readonly object cameraGate = new object();
        internal double CameraStart(int target,double now)
        {
            var current=activeCamera;
            return current!=null && current.Target==target ? current.Start : now;
        }
        internal void SetCamera(CameraPlan plan,int target=0,int index=0,int count=1,double start=0,LocalBot follow=null)
        {
            lock(cameraGate)
            {
                var old=activeCamera;
                if (plan==null || !InRoom || !Dialect.Calls)
                {
                    activeCamera=null;
                    if (old!=null && InRoom && Dialect.Calls) Call(CameraHelper.Visibility(Actor,false));
                    return;
                }
                if (old==null) Call(CameraHelper.Visibility(Actor,true));
                activeCamera=new CameraState { Plan=plan,Target=target,Index=index,Count=count,Start=start,FollowBot=follow };
            }
        }
        private void ShowCameraTo(int actor)
        {
            lock (cameraGate)
            {
                if (actor<=0 || !InRoom || !Dialect.Calls || activeCamera==null) return;
                var rpc=CameraHelper.Visibility(Actor,true);
                RaiseEvent(6,NebulaLocal.Protocol.Codec.W.Bytes(rpc.Write(Actor,ServerTime)),to:new[] {actor});
            }
        }
        private void PlayerLeftCamera(int actor)
        {
            lock(cameraGate)
                if (activeCamera?.Target==actor) SetCamera(null);
        }
        private void ApplyCamera(byte[] frame)
        {
            var state=activeCamera;
            if (state==null || !Dialect.Calls || frame.Length<62 || frame[20]!=17 || frame[38]!=19) return;
            Vec3 center;
            if (state.FollowBot!=null)
            {
                if (!state.FollowBot.InRoom || state.FollowBot.Room!=Room || state.FollowBot.Actor!=state.Target)
                { PlayerLeftCamera(state.Target); return; }
                center=state.FollowBot.Position;
            }
            else
            {
                lock(_lock)
                {
                    if (!_players.TryGetValue(state.Target,out var player) || player.LastUpdate==0) return;
                    if (!cameraCenters.TryGetValue(state.Target,out center)) center=player.Position;
                }
            }
            var pose=CameraHelper.Orbit(state.Plan,center,Now-state.Start,state.Index,state.Count);
            if (activeCamera==state) CameraHelper.Put(frame,pose);
        }
    }
}
