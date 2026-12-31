// SPDX-License-Identifier: GPL-3.0-only
namespace NebulaLocal.Config
{
    public sealed class BotConfig
    {
        public string Host = "127.0.0.1";
        public int ApiPort = 8088;
        public string ApiUrl;
        public string ApiBase => ApiUrl ?? $"http://{Host}:{ApiPort}";

        public string BotKey;
        public System.Func<string> Owner;
        public string PhotonHost;
        public int PhotonPort = 5055;
        public string Username;
        public string Password;
        public string World;
        public string Instance = "12345";
        public string Region = "us";
        public string Platform = "standalonewindows";
        public string UnityVersion = "2019.4.31f1";
        public string ClientVersion = "nebula-bots";
        public bool Encrypt = true;
    }
}
