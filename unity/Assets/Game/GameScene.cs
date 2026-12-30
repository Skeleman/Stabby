using UnityEngine;

namespace Stabby.Game
{
    public sealed class GameScene : MonoBehaviour
    {
        const float ReadyWithin = 2f, ReadyTimeoutSeconds = 20f;
        public Material TerrainMaterial, WaterMaterial, MistMaterial;
        GUIStyle style;
        float builtAt = -1f, lastLog = -10f, lastSeen = -1f, meshWait;
        readonly ShaderWarm warm = new ShaderWarm();

        void Start()
        {
            GameStatus.Mark("scene");
            Bench.Begin();
        }

        static bool ColumnsSettled(Unity.Entities.World view) => view?.GetExistingSystemManaged<ObjectColumnsSystem>()?.Settled ?? false;

        public static bool Shown(Unity.Entities.World view, Camera cam) =>
            cam != null && GameStatus.TerrainNearBehind == 0 && ColumnsSettled(view) && ObjectViewSystem.ReadyAround(cam.transform.position, ReadyWithin);

        void Update()
        {
            warm.Watch();
            if (GameStatus.WorldReady) return;
            var cam = Camera.main;
            Unity.Entities.World view = null;
            foreach (var w in Unity.Entities.World.All)
                if (w.Name == GameSettings.ViewClient) view = w;
            bool warmed = warm.Step(view, cam);
            if (!GameStatus.TerrainBuilt) return;
            float now = Time.realtimeSinceStartup;
            if (builtAt < 0f) builtAt = now;
            if (lastSeen >= 0f && ObjectViewSystem.PendingWhy == 512) meshWait += now - lastSeen;
            lastSeen = now;
            bool columns = ColumnsSettled(view), ready = Shown(view, cam);
            if (now - lastLog >= 1f)
            {
                lastLog = now;
                var p = cam != null ? cam.transform.position : default;
                Debug.Log($"ready-terms t={now - builtAt:F1} cam={cam != null} behind={GameStatus.TerrainBehind} nearBehind={GameStatus.TerrainNearBehind} columns={columns} objPending={ObjectViewSystem.Pending} why={ObjectViewSystem.PendingWhy} near={ObjectViewSystem.ReadyAround(p, ReadyWithin)} warmed={warmed}");
            }
            bool timedOut = now - builtAt > ReadyTimeoutSeconds;
            if (!warmed || !ready && !timedOut) return;
            warm.End(view);
            GameStatus.WorldReady = true;
            StartupOccupancy.Finish(ready ? "ready" : "ready timeout");
            Debug.Log($"world ready t={now - builtAt:F1} after terrain built ({now:F1} s since start), {(ready ? "passed" : "timed out")}, mesh build wait {meshWait:F1} s; load frames {GameStatus.LoadFrames}, {GameStatus.LoadSlow} over 33 ms, {GameStatus.LoadStalls} over 100 ms, longest {GameStatus.LoadWorst:F0} ms; shader warm-up {warm.Materials} materials; {(GameStatus.Lines.TryGetValue(GameSettings.ViewClient, out var map) ? map : "")}; {(GameStatus.Lines.TryGetValue("terrain~prep", out var prep) ? prep : "")}; {(GameStatus.Lines.TryGetValue("terrain~ready", out var tr) ? tr : "")}");
        }

        void OnGUI()
        {
            if (GameStatus.WorldReady) return;
            style ??= new GUIStyle(GUI.skin.label);
            style.fontSize = Mathf.Max(14, Screen.height / 40);
            string text = GameStatus.Failure != null ? "World failed to load; see Player.log"
                : $"Loading world... {Time.realtimeSinceStartup:F0} s{(string.IsNullOrEmpty(GameStatus.TerrainStage) ? "" : $" ({GameStatus.TerrainStage})")}";
            GUI.Label(new Rect(20, Screen.height - 3 * style.fontSize, Screen.width - 40, 2 * style.fontSize), text, style);
        }
    }
}
