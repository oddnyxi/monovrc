// SPDX-License-Identifier: GPL-3.0-only
using System.Linq;

namespace MonoVRC
{
    public static class PortalHelper
    {
        public static bool Spawn(string destination = "", bool atBot = false, string botId = null)
        {
            var bot = Bots.List.FirstOrDefault(b => b.InWorld &&
                !string.IsNullOrEmpty(b.Id) && (botId == null || b.Id == botId));
            if (bot == null)
            {
                Toast.Say(botId == null ? "Bring a bot into the world first" : "That bot is not in a world");
                return false;
            }

            string to = (destination ?? "").Trim();
            if (to.Contains("://"))
            {
                to = Text.Room(to);
                if (to == null)
                {
                    Toast.Say("Use a room link, world ID or world name");
                    return false;
                }
            }
            return Bots.Send("portal", "ids", new[] { bot.Id }, "to", to, "where", atBot ? "bots" : "me");
        }

        public static bool Here(bool atBot = false, string botId = null)
        {
            string room = People.Room();
            if (string.IsNullOrEmpty(room))
            {
                Toast.Say("Join a world first");
                return false;
            }
            return Spawn(room, atBot, botId);
        }

        public static bool Clear(string botId)
        {
            return !string.IsNullOrEmpty(botId) && Bots.Send("portalClear", "ids", new[] { botId });
        }

        public static bool ClearAll() => Bots.Send("portalClear");
    }
}
