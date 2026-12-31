// SPDX-License-Identifier: GPL-3.0-only
using System;
using UnityEngine;
using NebulaLocal.Core;

namespace MonoVRC
{
    static class CameraCheck
    {
        internal static bool Enabled;
        internal static string Status="Open your own camera to compare its position";
        internal static void Compare(Person me,byte[] frame)
        {
            if (!Enabled || me==null || !me.Here) return;
            try
            {
                if (!CameraHelper.TryReadMovement(me.Id,frame,out var a,out var b)) return;
                var indicator=me.Game.transform.Find(CameraHelper.Indicator);
                if (indicator==null || !indicator.gameObject.activeInHierarchy)
                { Status="Local indicator missing or inactive"; return; }
                var pos=indicator.position;
                float Distance(CameraHelper.TransformSample sample)
                {
                    var p=sample.Position;
                    return (new Vector3(p.x,p.y,p.z)-pos).magnitude;
                }
                Status="Indicator error   A "+Distance(a).ToString("0.000")+" m   B "+Distance(b).ToString("0.000")+" m";
            }
            catch (Exception) { Status="Indicator transform unavailable"; }
        }
    }
}
