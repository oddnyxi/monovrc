// SPDX-License-Identifier: GPL-3.0-only
namespace NebulaLocal.Photon
{
    public static class Ev
    {
        public const byte Voice = 1;
        public const byte NebulaCall = 177;
        public const byte PlayerSerialization = 7;
        public const byte ChatBoxMessage = 43;
        public const byte ChatBoxTyping = 44;
        public const byte Moderation = 33;
        public const byte Instantiate = 202;
        public const byte PropertiesChanged = 253;
        public const byte Leave = 254;
        public const byte Join = 255;
        public const byte Vec3Code = 0x56, QuatCode = 0x51;

        public static string NameOf(byte c) => c switch
        {
            1 => "Voice",
            177 => "NebulaCall",
            3 => "PastEvents",
            4 => "SyncEvents",
            5 => "SyncFinished",
            6 => "ProcessEvent",
            7 => "Movement",
            8 => "Interest",
            9 => "ReliableData",
            34 => "RateLimits",
            35 => "RateTick",
            40 => "ProfileUpdate",
            42 => "StateUpdate",
            60 => "PhysBones",
            204 => "Destroy",
            209 => "OwnershipRequest",
            210 => "OwnershipTransfer",
            12 => "PlayerSerial",
            33 => "Moderation",
            43 => "ChatBox",
            44 => "ChatTyping",
            202 => "Instantiate",
            253 => "PropsChanged",
            254 => "Leave",
            255 => "Join",
            _ => "Event" + c
        };
    }

    public static class P
    {
        public const byte ActorList = 252;
        public const byte PlayerProps = 249;
        public const byte GameProps = 248;
        public const byte Cache = 247;
        public const byte Receivers = 246;
        public const byte Data = 245;
        public const byte Code = 244;
        public const byte GameId = 255;
        public const byte ActorNr = 254;
        public const byte Token = 221;
        public const byte Address = 230;
        public const byte UserId = 225;
        public const byte JoinMode = 215;
        public const byte AuthParams = 216;
        public const byte Props = 251;
        public const byte TargetActor = 253;
    }
}
