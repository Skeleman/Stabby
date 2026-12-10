using UnityEngine;

namespace Stabby.Game
{
    public sealed class GameScene : MonoBehaviour
    {
        const float ReadyWithin = 2f, ReadyTimeoutSeconds = 20f;
        public Material TerrainMaterial, WaterMaterial, MistMaterial;
        GUIStyle style;
        float builtAt = -1f, lastLog = -10f, lastSeen = -1f, meshWait;

        void Start() => GameStatus.Mark("scene");

        void Update()
        {
            if (GameStatus.WorldReady || !GameStatus.TerrainBuilt) return;
            float now = Time.realtimeSinceStartup;
            if (builtAt < 0f) builtAt = now;
            if (lastSeen >= 0f && ObjectViewSystem.PendingWhy == 512) meshWait += now - lastSeen;
            lastSeen = now;
            var cam = Camera.main;
            bool columns = false;
            foreach (var w in Unity.Entities.World.All)
                if (w.Name == GameSettings.ViewClient) columns = w.GetExistingSystemManaged<ObjectColumnsSystem>()?.Settled ?? false;
            bool ready = cam != null && GameStatus.TerrainNearBehind == 0 && columns && ObjectViewSystem.ReadyAround(cam.transform.position, ReadyWithin);
            if (now - lastLog >= 1f)
            {
                lastLog = now;
                var p = cam != null ? cam.transform.position : default;
                Debug.Log($"ready-terms t={now - builtAt:F1} cam={cam != null} behind={GameStatus.TerrainBehind} nearBehind={GameStatus.TerrainNearBehind} columns={columns} objPending={ObjectViewSystem.Pending} why={ObjectViewSystem.PendingWhy} near={ObjectViewSystem.ReadyAround(p, ReadyWithin)}");
            }
            bool timedOut = now - builtAt > ReadyTimeoutSeconds;
            if (!ready && !timedOut) return;
            GameStatus.WorldReady = true;
            StartupOccupancy.Finish(ready ? "ready" : "ready timeout");
            Debug.Log($"world ready t={now - builtAt:F1} after terrain built ({now:F1} s since start), {(ready ? "passed" : "timed out")}, mesh build wait {meshWait:F1} s; load frames {GameStatus.LoadFrames}, {GameStatus.LoadSlow} over 33 ms, {GameStatus.LoadStalls} over 100 ms; {(GameStatus.Lines.TryGetValue(GameSettings.ViewClient, out var map) ? map : "")}; {(GameStatus.Lines.TryGetValue("terrain~prep", out var prep) ? prep : "")}; {(GameStatus.Lines.TryGetValue("terrain~ready", out var tr) ? tr : "")}");
        }

        void OnGUI()
        {
            if (GameStatus.WorldReady) return;
            style ??= new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(14, Screen.height / 40) };
            string text = GameStatus.Failure != null ? "World failed to load; see Player.log"
                : $"Loading world... {Time.realtimeSinceStartup:F0} s{(string.IsNullOrEmpty(GameStatus.TerrainStage) ? "" : $" ({GameStatus.TerrainStage})")}";
            GUI.Label(new Rect(20, Screen.height - 3 * style.fontSize, Screen.width - 40, 2 * style.fontSize), text, style);
        }
    }
}
