using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

using Terraria;
using Terraria.ID;
using Terraria.Localization;
using TerrariaApi.Server;

using TShockAPI;
using TShockAPI.Hooks;

namespace Crossplay
{
    [ApiVersion(2, 1)]
    public class CrossplayPlugin : TerrariaPlugin
    {
        /// <summary>
        /// Oldest client release the plugin knows how to translate. Anything older is
        /// left untouched (the server will reject it anyway).
        /// </summary>
        public const int MinimumRelease = 269; // v1.4.4.0

        /// <summary>
        /// Human readable label for the release numbers we know about. Used for logging
        /// only: unknown releases fall back to "release NNN".
        /// </summary>
        private static readonly Dictionary<int, string> VersionLabels = new()
        {
            { 269, "v1.4.4.0" },
            { 270, "v1.4.4.1" },
            { 271, "v1.4.4.2" },
            { 272, "v1.4.4.3" },
            { 273, "v1.4.4.4" },
            { 274, "v1.4.4.5" },
            { 275, "v1.4.4.6" },
            { 276, "v1.4.4.7" },
            { 277, "v1.4.4.8" },
            { 278, "v1.4.4.8.1" },
            { 279, "v1.4.4.9" },
            { 315, "v1.4.5.0-2" },
            { 316, "v1.4.5.3" },
            { 317, "v1.4.5.4" },
            { 318, "v1.4.5.5" },
            { 319, "v1.4.5.6" },
            { 325, "v1.4.5.7" },
            { 326, "v1.4.5.8" },
            { 329, "v1.4.6.0-2" },
        };

        public override string Name => "Crossplay";

        public override string Author => "Moneylover3246";

        public override string Description => "Enables crossplay for terraria";

        public override Version Version => new(3, 0, 0);

        public CrossplayConfig Config { get; } = new();

        public int[] ClientVersions { get; } = new int[Main.maxPlayers];

        public static CrossplayPlugin Instance { get; private set; }

        public static string SavePath => Path.Combine(TShock.SavePath, "Crossplay.json");

        /// <summary>
        /// Highest item id each client release is able to understand. Releases missing
        /// from this map (newer than the server, or simply unknown) are not filtered at
        /// all, see <see cref="ItemFilter"/>.
        /// </summary>
        public Dictionary<int, int> MaxItems { get; } = BuildMaxItems();

        private static Dictionary<int, int> BuildMaxItems()
        {
            var map = new Dictionary<int, int>();
            for (int release = 269; release <= 273; release++)
            {
                map[release] = 5452; // v1.4.4.0 - v1.4.4.4
            }
            for (int release = 274; release <= 279; release++)
            {
                map[release] = 5455; // v1.4.4.5 - v1.4.4.9
            }
            for (int release = 315; release <= 318; release++)
            {
                map[release] = 6144; // v1.4.5.0 - v1.4.5.5
            }
            map[319] = 6146; // v1.4.5.6
            map[325] = 6195; // v1.4.5.7
            map[326] = 6195; // v1.4.5.8
            map[329] = 6195; // v1.4.6.0 - v1.4.6.2
            return map;
        }

        public CrossplayPlugin(Main game) : base(game)
        {
            Instance = this;
            Order = -1;
        }

        public override void Initialize()
        {
            // Main.curRelease is a constant of the OTAPI build the plugin is compiled
            // against, so every client is spoofed to the release of the server it is
            // running on without any version table to keep up to date.

            ServerApi.Hooks.NetSendBytes.Register(this, ItemFilter.OnSendBytes);
            ServerApi.Hooks.GameInitialize.Register(this, OnInitialize);
            ServerApi.Hooks.GamePostInitialize.Register(this, OnPostInitialize);
            ServerApi.Hooks.NetGetData.Register(this, OnGetData, int.MaxValue);
            ServerApi.Hooks.ServerLeave.Register(this, OnLeave);

            GeneralHooks.ReloadEvent += OnReload;
        }

        private void OnInitialize(EventArgs args)
        {
            if (!File.Exists(TShock.SavePath))
            {
                Directory.CreateDirectory(TShock.SavePath);
            }
            bool writeConfig = true;
            if (File.Exists(SavePath))
            {
                Config.Read(SavePath, out writeConfig);
            }
            if (writeConfig)
            {
                Config.Write(SavePath);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                ServerApi.Hooks.NetSendBytes.Deregister(this, ItemFilter.OnSendBytes);
                ServerApi.Hooks.GameInitialize.Deregister(this, OnInitialize);
                ServerApi.Hooks.GamePostInitialize.Deregister(this, OnPostInitialize);
                ServerApi.Hooks.NetGetData.Deregister(this, OnGetData);
                ServerApi.Hooks.ServerLeave.Deregister(this, OnLeave);

                GeneralHooks.ReloadEvent -= OnReload;
            }
            base.Dispose(disposing);
        }

        private void OnReload(ReloadEventArgs args)
        {
            bool writeConfig = true;
            if (File.Exists(SavePath))
            {
                Config.Read(SavePath, out writeConfig);
            }
            if (writeConfig)
            {
                Config.Write(SavePath);
            }
        }

        private void OnPostInitialize(EventArgs e)
        {
            StringBuilder sb = new StringBuilder()
                .Append("Crossplay has been enabled.\n")
                .Append($"Server: {Label(Main.curRelease)} (release {Main.curRelease})\n")
                .Append($"Any client reporting release {MinimumRelease} ({Label(MinimumRelease)}) or newer is accepted and rewritten to the server release.\n")
                .Append("\nIf there are any issues please report them here: https://github.com/Moneylover3246/Crossplay");

            Console.ForegroundColor = ConsoleColor.Magenta;
            Console.WriteLine("-------------------------------------");

            Console.ForegroundColor = ConsoleColor.Blue;
            Console.WriteLine(sb.ToString());

            Console.ForegroundColor = ConsoleColor.Magenta;
            Console.WriteLine("-------------------------------------");
            Console.ResetColor();
        }

        private void OnGetData(GetDataEventArgs args)
        {
            int who = args.Msg.whoAmI;
            if (who < 0 || who >= Main.maxPlayers)
            {
                return;
            }

            if (ClientVersions[who] == 0 && args.MsgID != PacketTypes.ConnectRequest)
            {
                return;
            }

            // args.Length covers the message id byte as well, so the payload itself is
            // one byte shorter and starts at args.Index.
            if (args.Index < 3 || args.Length < 1)
            {
                return;
            }
            int payloadLength = args.Length - 1;
            if (args.Index + payloadLength > args.Msg.readBuffer.Length)
            {
                return;
            }

            switch (args.MsgID)
            {
                case PacketTypes.ConnectRequest:
                    OnConnectRequest(args, who, payloadLength);
                    break;
                case PacketTypes.PlayerInfo:
                    OnPlayerInfo(args, who, payloadLength);
                    break;
            }
        }

        private void OnConnectRequest(GetDataEventArgs args, int who, int payloadLength)
        {
            string clientVersion;
            try
            {
                using (var reader = new BinaryReader(new MemoryStream(args.Msg.readBuffer, args.Index, payloadLength)))
                {
                    clientVersion = reader.ReadString();
                }
            }
            catch
            {
                return;
            }

            // "Terraria" + release, release may grow past three digits some day.
            string digits = new string(clientVersion
                .Reverse()
                .TakeWhile(char.IsDigit)
                .Reverse()
                .ToArray());

            if (!int.TryParse(digits, out int release) || release <= 0)
            {
                Log($"Could not read a version out of \"{clientVersion}\" (index {who}).", color: ConsoleColor.Yellow);
                return;
            }

            if (release == Main.curRelease)
            {
                ClientVersions[who] = -1;
                return;
            }

            if (release < MinimumRelease)
            {
                Log($"Not translating index {who}: {Label(release)} is older than the minimum supported release ({MinimumRelease}).",
                    color: ConsoleColor.Yellow);
                return;
            }

            ClientVersions[who] = release;

            NetMessage.SendData(9, who, -1, NetworkText.FromLiteral("Fixing Version..."), 1);

            byte[] connectRequest = new PacketFactory()
                .SetType(1)
                .PackString($"Terraria{Main.curRelease}")
                .GetByteData();

            // The rewrite happens in place: the reader already took the packet length
            // from the buffer, so the new packet has to be exactly the same size.
            if (connectRequest.Length != payloadLength + 3)
            {
                ClientVersions[who] = 0;
                Log($"Not translating index {who}: \"{clientVersion}\" does not fit into a Terraria{Main.curRelease} connect request.",
                    color: ConsoleColor.Yellow);
                return;
            }

            Buffer.BlockCopy(connectRequest, 0, args.Msg.readBuffer, args.Index - 3, connectRequest.Length);

            Log($"Changing version of index {who} from {Label(release)} => {Label(Main.curRelease)}", color: ConsoleColor.Green);
        }

        private void OnPlayerInfo(GetDataEventArgs args, int who, int payloadLength)
        {
            if (!Config.Settings.SupportJourneyClients || payloadLength < 30)
            {
                return;
            }

            // PlayerInfo ends with three BitsBytes: difficulty/journey flags, journey
            // options and permanent power-ups. The flags we care about are the third
            // one from the end, so nothing before them has to be parsed.
            byte[] buffer = args.Msg.readBuffer;
            int last = args.Index + payloadLength - 1;
            byte powerUps = buffer[last];
            byte journeyOptions = buffer[last - 1];
            byte flags = buffer[last - 2];

            // Those three bytes always leave their unused bits cleared. If they are not,
            // the packet does not end the way we expect and touching it would corrupt
            // the player data instead of fixing it.
            if ((powerUps & 0x80) != 0 || (journeyOptions & 0xE0) != 0 || (flags & 0xF0) != 0)
            {
                return;
            }
            // Classic (bit 0) and mediumcore (bit 1) are mutually exclusive.
            if ((flags & 0x03) == 0x03)
            {
                return;
            }

            if (Main.GameMode == GameModeID.Creative)
            {
                if ((flags & 0x08) == 0x08)
                {
                    return;
                }
                buffer[last - 2] = (byte)(flags | 0x08);
                Log($"Enabled journey mode for index {who}", color: ConsoleColor.Green);
                if (Main.ServerSideCharacter)
                {
                    NetMessage.SendData(4, who, -1, null, who);
                }
                return;
            }

            if (TShock.Config.Settings.SoftcoreOnly && (flags & 0x03) != 0)
            {
                return;
            }

            if ((flags & 0x08) == 0x08)
            {
                buffer[last - 2] = (byte)(flags & ~0x08);
                Log($"Disabled journey mode for index {who}", color: ConsoleColor.Green);
            }
        }

        private void OnLeave(LeaveEventArgs args)
        {
            ClientVersions[args.Who] = 0;
        }

        internal static string Label(int release)
        {
            return VersionLabels.TryGetValue(release, out string label) ? label : $"release {release}";
        }

        public void Log(string message, bool debug = false, ConsoleColor color = ConsoleColor.White)
        {
            if (debug)
            {
                if (Config.Settings.DebugMode)
                {
                    Console.ForegroundColor = color;
                    Console.WriteLine($"[Crossplay Debug] {message}");
                    Console.ResetColor();
                }
                return;
            }
            Console.ForegroundColor = color;
            Console.WriteLine($"[Crossplay] {message}");
            Console.ResetColor();
        }
    }
}
