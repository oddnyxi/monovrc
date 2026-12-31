// SPDX-License-Identifier: GPL-3.0-only
namespace MonoVRC
{
    public struct Spot
    {
        public readonly float X, Y, W, H;

        public Spot(float x, float y, float w, float h)
        {
            X = x;
            Y = y;
            W = w;
            H = h;
        }
    }

    public static class Spec
    {
        public const string Name = "M O N O";

        public static string Back = "070714";
        public static string Card = "0e0e20";
        public static string Edge = "1a1a35";
        public static string Curl = "181831";
        public static string Top = "111125", Deep = "030309";
        public static string PillTop = "101021", PillLow = "050509", Rim = "4a1030";
        public static string Accent = "ff0047";
        public static string Low = "950a2f";
        public static string Lit = "7e0021";
        public static string Over = "4a0a1e";
        public static string Strong = "c4003a", Icon = "e0003e", Pale = "ff6b91";
        public static string Worn = "b0123c", Soft = "ff7a9c", HudRed = "ff1450";
        public const string Dim = "8c8c99";
        public const string Said = "6c6c78";
        public const string Bright = "f4f4f8";

        public const float Size = 1024, Left = 65, Wide = 894, Round = 16;
        const float Button = 200, Step = (Wide - Button) / 3;

        public static readonly Spot Logo = new Spot(456, 61, 112, 112);
        public static readonly Spot Expand = new Spot(887, 27, 72, 72);
        public static readonly Spot Console = new Spot(Left, 303, Wide, 487);
        public static readonly Spot Ornament = new Spot(-41, 0, 1106, 168);
        public static readonly Spot Word = new Spot(212, 918, 600, 76);
        public static readonly Spot Notice = new Spot(112, 914, 800, 84);

        public static Spot Small(int i)
        {
            return new Spot(Left + i * 120, 27, 96, 96);
        }

        public static Spot Link(int i)
        {
            return new Spot(Left + i * Step, 194, Button, 86);
        }

        public static Spot Action(int i)
        {
            return new Spot(Left + i * Step, 813, Button, 86);
        }

        public static Spot Flap(int i)
        {
            return new Spot(964, 346 + i * 202, 46, 190);
        }

        public const int Row = 4;
        public const float TileW = Button, TileH = 176, TileStep = Step, TileDown = 208, HubY = 234;

        public static readonly Spot LoadPanel = new Spot(0, 142, 1077, 300), LoadSign = new Spot(0, 522, 404, 404);
        public static readonly Spot LoadPhoto = new Spot(-346.5f, 0, 336, 252);
        public static readonly Spot LoadTo = new Spot(180, 108, 666, 36), LoadWorld = new Spot(180, 64, 666, 56);
        public static readonly Spot LoadBar = new Spot(180, 160, 666, 16);
        public static readonly Spot LoadLeft = new Spot(30, 128, 366, 36), LoadRight = new Spot(330, 128, 366, 36);
        public static readonly Spot LoadHome = new Spot(9, 58, 324, 84), LoadGo = new Spot(351, 58, 324, 84);

        public static readonly Spot LoginPanel = new Spot(0, 32, 860, 960);
        public static readonly Spot LoginSign = new Spot(-150, 0, 210, 210), LoginWord = new Spot(130, 0, 320, 90);

        public static readonly Spot HudFrame = new Spot(0, 0, 700, 240);
        public static readonly Spot HudTitle = new Spot(0, 69, 210, 30), HudText = new Spot(0, -14, 530, 90);
        public const float BubbleH = 58;

        public const float Gap = 82, Wing = 470;
        public const float ListW = 598, ListH = 1068, ListY = -25;
        public const float StatW = 341, StatH = 641, StatY = 187;
        public const float MusicX = 75, MusicY = -153, MusicW = 874, MusicH = 138, Banner = 104;
    }
}
