// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Linq;
using NebulaLocal.Core;
using NebulaLocal.Types;

namespace NebulaLocal.Cli
{
    internal static class CameraSelfTest
    {
        internal static string Run()
        {
            string[] samples = {
                "6A5FD962000100000024003A31383641312F5573657243616D657261496E64696361746F722F496E64696361746F720E00FF000000000800000010004368616E67655669736962696C69747900000000070500020A01000800",
                "6AFFDD62000100000024003A31383641312F5573657243616D657261496E64696361746F722F496E64696361746F720E00FF000000000800000010004368616E67655669736962696C69747900000000070500020A01000801",
                "6A938A5B002D00000025003A3434414132312F5573657243616D657261496E64696361746F722F496E64696361746F720E00FF000000000800000010004368616E67655669736962696C69747900000000070500020A01000800",
                "6AA58C5B002D00000025003A3434414132312F5573657243616D657261496E64696361746F722F496E64696361746F720E00FF000000000800000010004368616E67655669736962696C69747900000000070500020A01000801",
            };
            foreach (string hex in samples)
            {
                byte[] wire=Convert.FromHexString(hex);
                int actor=BitConverter.ToInt32(wire,5), time=BitConverter.ToInt32(wire,1);
                bool on=wire[wire.Length-1]!=0;
                var parsed=Rpc.Read(wire);
                if (parsed==null || parsed.Args.Length!=1 || !Equals(parsed.Args[0],on) ||
                    !wire.SequenceEqual(CameraHelper.Visibility(actor,on).Write(actor,time)))
                    return "FAIL: visibility RPC";
            }
            var plan=new CameraPlan();
            for (int shape=0;shape<CameraPlan.Shapes.Length;shape++)
            for (int i=0;i<4;i++)
            {
                plan.Shape=shape;
                var pos=CameraHelper.Orbit(plan,new Vec3(1,2,3),1.0,i,4);
                var b=Body.At(1.0,i%2==1);
                PoseReader.Write(b,21,new Vec3(3,2,1),Quat.Identity,23);
                var old=(byte[])b.Clone();
                CameraHelper.Put(b,pos);
                if (!old.Take(21).SequenceEqual(b.Take(21)) || !old.Skip(38).SequenceEqual(b.Skip(38)))
                    return "FAIL: bytes outside camera pose changed";
                var result=PoseReader.Read(b,21);
                var q=result.Item2;
                if (!(Vec3.Distance(result.Item1,pos.Position)<.0001f) ||
                    !(Math.Abs(q.x*q.x+q.y*q.y+q.z*q.z+q.w*q.w-1)<.01))
                    return "FAIL: pose serialization";
            }
            return "PASS: four visibility RPCs and 20 orbit frames. Offline only.";
        }
    }
}
