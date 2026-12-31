// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Json;

namespace NebulaLocal.Core
{
    public sealed partial class BotManager
    {
        private volatile Acting _acting;

        private void Act(JsonElement j)
        {
            var what = Str(j, "what");
            var was = _acting?.What == what ? _acting : null;
            double now = LocalBot.Now;
            _acting = what != "random" && !Acts.All.ContainsKey(what) ? null : new Acting
            {
                What = what,
                Speed = Sys.Clamp(Dbl(j, "speed"), 0.1, 4),
                Strength = Dbl(j, "strength"),
                Together = Bool(j, "together"),
                Every = Dbl(j, "every"),
                Since = was?.Since ?? now,
                Changed = now,
                Done = was?.Moved(now) ?? 0
            };
            SetRates();
        }
    }
}
