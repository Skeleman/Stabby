using Unity.NetCode;
using Unity.Networking.Transport;
using Unity.Networking.Transport.Utilities;
using UnityEngine.SceneManagement;

namespace Stabby.Game
{
    [UnityEngine.Scripting.Preserve]
    public sealed class GameBootstrap : ClientServerBootstrap
    {
        public override bool Initialize(string defaultWorldName)
        {
            if (SceneManager.GetActiveScene().name != GameSettings.Scene)
            {
                CreateLocalWorld(defaultWorldName);
                return true;
            }
            StartupOccupancy.Begin(UnityEngine.Time.realtimeSinceStartup);
            GameStatus.Mark("bootstrap");
            UnityEngine.Application.runInBackground = true;
            NetworkStreamReceiveSystem.DriverConstructor = new WideWindowDriver();
            if (GameSettings.Joining)
            {
                if (!GameSettings.JoinEndpoint(out var host))
                {
                    UnityEngine.Debug.LogError($"{GameSettings.JoinVariable}={GameSettings.Join} is not an IPv4 address with an optional :port");
                    return true;
                }
                AutoConnectPort = 0;
                var client = CreateClientWorld(GameSettings.ViewClient);
                var request = client.EntityManager.CreateEntity(typeof(NetworkStreamRequestConnect));
                client.EntityManager.SetComponentData(request, new NetworkStreamRequestConnect { Endpoint = host });
                UnityEngine.Debug.Log($"Stabby: joining {host.Address}");
                return true;
            }
            DefaultListenAddress = GameSettings.ListenAddress;
            AutoConnectPort = GameSettings.ActivePort;
            CreateServerWorld("Server");
            foreach (var name in GameSettings.Clients) CreateClientWorld(name);
            GameStatus.Mark("worlds");
            return true;
        }
    }

    public sealed class WideWindowDriver : INetworkStreamDriverConstructor
    {
        public void CreateClientDriver(Unity.Entities.World world, ref NetworkDriverStore driverStore, NetDebug netDebug)
        {
            var s = DefaultDriverBuilder.GetNetworkClientSettings();
            s.WithReliableStageParameters(windowSize: GameSettings.ReliableWindow);
            DefaultDriverBuilder.RegisterClientDriver(world, ref driverStore, netDebug, s);
        }

        public void CreateServerDriver(Unity.Entities.World world, ref NetworkDriverStore driverStore, NetDebug netDebug)
        {
            var s = DefaultDriverBuilder.GetNetworkServerSettings();
            s.WithReliableStageParameters(windowSize: GameSettings.ReliableWindow);
            DefaultDriverBuilder.RegisterServerDriver(world, ref driverStore, netDebug, s);
        }
    }

    public static class GameSettings
    {
        public const string Scene = "Game";
        public const ushort Port = 7979;
        public const string PortVariable = "STABBY_PORT";
        public static ushort ActivePort => ushort.TryParse(System.Environment.GetEnvironmentVariable(PortVariable), out var p) && p != 0 ? p : Port;
        public const string ListenVariable = "STABBY_LISTEN";
        public static NetworkEndpoint ListenAddress => GraphicsSwitches.Arg("listen", ListenVariable) == "local" ? NetworkEndpoint.LoopbackIpv4 : NetworkEndpoint.AnyIpv4;
        public const ulong Seed = 3;
        public const string SeedVariable = "STABBY_SEED";
        public static ulong ActiveSeed => ulong.TryParse(System.Environment.GetEnvironmentVariable(SeedVariable), out var s) && s != 0 ? s : Seed;
        public const string SizeVariable = "STABBY_SIZE";
        public static readonly int Size = int.TryParse(System.Environment.GetEnvironmentVariable(SizeVariable), out var n) && n > 0 ? n : Stabby.World.WorldConfig.GameSize;
        public const int PieceBytes = 1024;
        public const int PiecesPerTick = 256, BacklogBytes = 96 * 1024;
        public const int ReliableWindow = 128;
        public const float WalkSpeed = Stabby.World.Walk.Speed, SprintSpeed = Stabby.World.Walk.SprintSpeed, JumpSpeed = Stabby.World.Walk.JumpSpeed, Gravity = Stabby.World.Walk.Gravity;
        public static float GraphicsQuality = 1f, GraphicsScale = 1f;
        static Stabby.World.QualityLevel graphicsLevel;
        public static string GraphicsLevel = "";
        public const string QualityVariable = "STABBY_QUALITY";

        public static void UseQuality(Stabby.World.QualityDef def)
        {
            var level = def.Pick(GraphicsSwitches.Arg("quality", QualityVariable));
            Stabby.Viewer.TerrainLook.FadeScale = def.Pick(null).Scale / level.Scale;
            Stabby.Viewer.TerrainLook.ObjectFadeScale = def.Pick(null).Scale / level.DetailScale;
            Stabby.Viewer.TerrainLook.NearScale = System.Math.Min(1f, level.Scale * level.Scale);
            Stabby.Viewer.TerrainLook.PaveFade = float.TryParse(GraphicsSwitches.Arg("paving", "STABBY_PAVING"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float pave) ? pave : 0;
            graphicsLevel = level;
            GraphicsLevel = level.Id;
            GraphicsQuality = GraphicsScale = level.Scale;
            GraphicsSwitches.Apply(level);
        }

        public static void UseLines(float lines)
        {
            if (graphicsLevel != null) GraphicsQuality = graphicsLevel.ScaleAt(lines);
        }
        public const string JoinVariable = "STABBY_JOIN";
        public static string Join => System.Environment.GetEnvironmentVariable(JoinVariable);
        public static bool Joining => !string.IsNullOrWhiteSpace(Join);

        public static bool JoinEndpoint(out NetworkEndpoint host)
        {
            string text = Join.Trim();
            ushort port = ActivePort;
            int colon = text.LastIndexOf(':');
            if (colon >= 0)
            {
                if (!ushort.TryParse(text.Substring(colon + 1), out port) || port == 0) { host = default; return false; }
                text = text.Substring(0, colon);
            }
            return NetworkEndpoint.TryParse(text, port, out host, NetworkFamily.Ipv4);
        }

        public const string ClientsVariable = "STABBY_CLIENTS";
        static readonly string[] PairClients = { "Client1", "Client2" }, SoloClients = { ViewClient };
        public static string[] Clients => !Joining && System.Environment.GetEnvironmentVariable(ClientsVariable) == "2" ? PairClients : SoloClients;
        public static void UsePairClients() => System.Environment.SetEnvironmentVariable(ClientsVariable, "2");
        public const string FullStreamClient = "Client2";
        public const string ViewClient = "Client1";
    }
}
