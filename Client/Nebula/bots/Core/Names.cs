// SPDX-License-Identifier: GPL-3.0-only
using System.Security.Cryptography;

namespace NebulaLocal.Core
{
    public static class Names
    {
        private static readonly string[] A =
            "Cosmic Lunar Solar Astral Velvet Sleepy Sparkly Fuzzy Neon Pixel Mellow Cloudy Frosty Honey Midnight Dizzy Cozy Starry Turbo Mystic Minty Peachy Shadow Silver Golden Crimson Hazel Misty Bouncy Wobbly Quiet Sunny Stormy Lucky Dreamy Electric Vapor Glitchy Snowy Bubbly".Split(' ');

        private static readonly string[] B =
            "Fox Wolf Pup Otter Panda Raven Lynx Bunny Tiger Moth Koala Gecko Husky Falcon Badger Ferret Dragon Kitten Shiba Corgi Seal Hyena Possum Raccoon Marten Owl Deer Protogen Mouse Bear Shark Axolotl Penguin Sparrow Bat Comet Nova Orbit Quasar Pulsar".Split(' ');

        private static readonly string[] Status =
        {
            "just vibing",
            "orbiting something",
            "send snacks",
            "beep boop",
            "lost in space",
            "afk in spirit",
            "new here",
            "looking for worlds",
            "hydrate!",
            "half asleep",
            "dancing",
            "ask me about stars",
            "collecting portals",
            "zoomies"
        };

        private static readonly string[] Bio =
        {
            "Probably floating around somewhere.",
            "I like quiet worlds and loud music.",
            "Here for the avatars.",
            "Professional orbiter.",
            "Star gazer, snack enjoyer.",
            "Say hi, I don't bite.",
            "Always in the same three worlds.",
            "Made of stardust and bad sleep."
        };

        private static T Pick<T>(T[] l) => l[RandomNumberGenerator.GetInt32(l.Length)];

        public static string Name() => Pick(A) + (RandomNumberGenerator.GetInt32(3) == 0 ? " " : "") + Pick(B) + (
            RandomNumberGenerator.GetInt32(4) == 0 ? "" : RandomNumberGenerator.GetInt32(1, 1000).ToString());

        public static string Password() =>
            new(RandomNumberGenerator.GetItems<char>("abcdefghjkmnpqrstuvwxyzABCDEFGHJKMNPQRSTUVWXYZ23456789", 18));

        public static (string status, string text, string bio) Profile() =>
            (Pick(new[] { "active", "join me", "active", "ask me" }), Pick(Status), Pick(Bio));

        public static T One<T>(T[] l) => Pick(l);
    }
}
