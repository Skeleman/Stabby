using System.Collections.Generic;
using System.Linq;
using Stabby.World;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        static System.Collections.IEnumerator ContactLookTour(Camera cam, string dir)
        {
            GameStatus.HoldCamera = true;
            cam.fieldOfView = 60f;
            PrecipSystem.PinnedPrecip = 0f;
            PrecipSystem.PinnedCover = 0.2f;
            ObjectField field = null;
            Ground ground = default;
            ContactFieldSystem contact = null;
            foreach (var w in Unity.Entities.World.All)
            {
                var f = w.Name == GameSettings.ViewClient ? w.GetExistingSystemManaged<ObjectColumnsSystem>()?.Field : null;
                var q = f == null ? default : w.EntityManager.CreateEntityQuery(typeof(Ground));
                if (f == null || q.CalculateEntityCount() != 1) continue;
                field = f;
                ground = q.GetSingleton<Ground>();
                contact = w.GetExistingSystemManaged<ContactFieldSystem>();
                break;
            }
            if (field == null) { GameStatus.Lines["~contactlook"] = GameStatus.Failure = "contactlook: no object field"; yield break; }
            var find = System.Threading.Tasks.Task.Run(() => field.Discoveries());
            while (!find.IsCompleted) yield return null;
            if (find.IsFaulted) { GameStatus.Lines["~contactlook"] = GameStatus.Failure = "contactlook: " + find.Exception; yield break; }
            var vents = find.Result.Where(o => field.IsVent(o) && field.VentKind(o) == ObjectField.Geyser).OrderBy(o => new Vector2(o.X - home.x, o.Z - home.z).sqrMagnitude).ToArray();
            if (vents.Length == 0) { GameStatus.Lines["~contactlook"] = GameStatus.Failure = "contactlook: no geyser in this world"; yield break; }
            for (var w = ShowHour(10f, 0.5f); w.MoveNext();) yield return null;
            var sky = DayNightSystem.Shown;
            var sun = new Vector3(sky.SunX, 0, sky.SunZ);
            if (sun.sqrMagnitude < 1e-6f) sun = Vector3.forward;
            sun.Normalize();
            var side = new Vector3(sun.z, 0, -sun.x);
            int across = field.ChunksAcross;
            ObjectInstance rock = default;
            ObjectInstance vent = default;
            float best = float.MaxValue;
            foreach (var v in vents.Take(4))
            {
                int cx = (int)(v.X / field.ChunkMeters), cz = (int)(v.Z / field.ChunkMeters);
                for (int z = Mathf.Max(0, cz - 1); z <= Mathf.Min(across - 1, cz + 1); z++)
                    for (int x = Mathf.Max(0, cx - 1); x <= Mathf.Min(across - 1, cx + 1); x++)
                        foreach (var o in field.Chunk(x, z))
                        {
                            var d = field.Library.Objects[o.Def];
                            if (d.Parts[0].Shape != ObjectPart.Rock || o.Size > 0.8f || o.Size < 0.25f) continue;
                            float dist = new Vector2(o.X - v.X, o.Z - v.Z).magnitude;
                            if (dist < 3f || dist >= best) continue;
                            best = dist; rock = o; vent = v;
                        }
                if (best < 14f) break;
            }
            if (best == float.MaxValue) { GameStatus.Lines["~contactlook"] = GameStatus.Failure = "contactlook: no small rock near a geyser"; yield break; }
            var foot = new Vector3(rock.X, ground.HeightAt(rock.X, rock.Z), rock.Z);
            for (int n = 0; n < 2; n++)
            {
                float reach = n == 0 ? 1.5f : 3.2f;
                var eye = foot + (sun + side * 0.6f).normalized * reach;
                eye.y = ground.HeightAt(eye.x, eye.z) + (n == 0 ? 0.55f : 1.3f);
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(foot + Vector3.up * 0.1f - eye));
                for (var w = Settle(200); w.MoveNext();) yield return null;
                for (int k = 0; k < 1800 && (ObjectViewSystem.Pending > 0 || contact == null || !contact.Built); k++) yield return null;
                for (var w = Settle(30); w.MoveNext();) yield return null;
                for (var w = ContactPair(cam, dir, n == 0 ? "contact-rock-close" : "contact-rock-near"); w.MoveNext();) yield return null;
                var win = contact.Window;
                var data = contact.Data;
                int ti = (int)((rock.X - win.X0) / win.TexelM), tj = (int)((rock.Z - win.Z0) / win.TexelM);
                var row = new List<string>();
                for (int i = ti - 4; i <= ti + 4; i++) row.Add(i < 0 || i >= ContactFieldSystem.Res || tj < 0 || tj >= ContactFieldSystem.Res ? "-" : data[4 * (tj * ContactFieldSystem.Res + i)].ToString());
                var cols = new List<ObjectColumn>();
                field.ContactsOf(rock, cols);
                GameStatus.Lines["~contactlook band " + n] = string.Format(System.Globalization.CultureInfo.InvariantCulture, "contactlook {0}: ground band past the column edge along +x: coarse {1}, fine {2}; maps hold {3:F1} MB", n, Band(contact.Window, contact.Data, rock.X, rock.Z, cols.Count > 0 ? cols[0].R : 0), Band(contact.FineWindow, contact.FineData, rock.X, rock.Z, cols.Count > 0 ? cols[0].R : 0), contact.Bytes / 1048576.0);
                GameStatus.Lines["~contactlook " + n] = string.Format(System.Globalization.CultureInfo.InvariantCulture, "contactlook {0}: {1} size {2:F2} at {3:F2},{4:F2}, {5:F1} m from geyser {6:F0},{7:F0}, column r {8}, eye {9:F2},{10:F2},{11:F2}, texel {12:F3} m, stamp bytes along x through the rock [{13}]", n, field.Library.Objects[rock.Def].Id, rock.Size, rock.X, rock.Z, best, vent.X, vent.Z, string.Join("/", cols.Select(c => c.R.ToString("F3", System.Globalization.CultureInfo.InvariantCulture))), eye.x, eye.y, eye.z, win.TexelM, string.Join(" ", row));
            }
            for (int n = 0; n < 2; n++)
            {
                if (!AimCamp(cam, n)) { GameStatus.Lines["~contactlook camp"] = "contactlook: no campsite"; break; }
                for (var w = Settle(200); w.MoveNext();) yield return null;
                for (int k = 0; k < 1800 && (ObjectViewSystem.Pending > 0 || !contact.Built); k++) yield return null;
                for (var w = Settle(30); w.MoveNext();) yield return null;
                for (var w = ContactPair(cam, dir, n == 0 ? "contact-camp-close" : "contact-camp-mid"); w.MoveNext();) yield return null;
            }
            foreach (var (mode, name) in new[] { (0, "contact-wall"), (3, "contact-boulder") })
            {
                if (!AimContact(cam, mode)) { GameStatus.Lines["~contactlook " + name] = "contactlook: nothing for " + name; continue; }
                for (var w = Settle(200); w.MoveNext();) yield return null;
                for (int k = 0; k < 1800 && (ObjectViewSystem.Pending > 0 || !contact.Built); k++) yield return null;
                for (var w = Settle(30); w.MoveNext();) yield return null;
                for (var w = ContactPair(cam, dir, name); w.MoveNext();) yield return null;
            }
            ObjectColumn wide = default;
            string wideId = null;
            var wideCols = new List<ObjectColumn>();
            int vx = (int)(vent.X / field.ChunkMeters), vz = (int)(vent.Z / field.ChunkMeters);
            for (int z = Mathf.Max(0, vz - 2); z <= Mathf.Min(across - 1, vz + 2); z++)
                for (int x = Mathf.Max(0, vx - 2); x <= Mathf.Min(across - 1, vx + 2); x++)
                    foreach (var o in field.Chunk(x, z))
                    {
                        wideCols.Clear();
                        field.ContactsOf(o, wideCols);
                        foreach (var c in wideCols)
                            if (c.R > wide.R) { wide = c; wideId = field.Library.Objects[o.Def].Id; }
                    }
            if (wideId == null) { GameStatus.Lines["~contactlook large"] = "contactlook: no contact column near the geyser"; yield break; }
            var wideFoot = new Vector3(wide.X, ground.HeightAt(wide.X, wide.Z), wide.Z);
            var wideEye = wideFoot + (sun + side * 0.6f).normalized * (wide.R * 1.6f + 3f);
            wideEye.y = ground.HeightAt(wideEye.x, wideEye.z) + 1.4f;
            var edgeFoot = wideFoot + (wideEye - wideFoot).normalized * wide.R;
            edgeFoot.y = ground.HeightAt(edgeFoot.x, edgeFoot.z);
            cam.transform.SetPositionAndRotation(wideEye, Quaternion.LookRotation(edgeFoot + Vector3.up * 0.2f - wideEye));
            for (var w = Settle(200); w.MoveNext();) yield return null;
            for (int k = 0; k < 1800 && (ObjectViewSystem.Pending > 0 || !contact.Built); k++) yield return null;
            for (var w = Settle(30); w.MoveNext();) yield return null;
            for (var w = ContactPair(cam, dir, "contact-large"); w.MoveNext();) yield return null;
            GameStatus.Lines["~contactlook large"] = string.Format(System.Globalization.CultureInfo.InvariantCulture, "contactlook large: {0} column r {1:F2} at {2:F1},{3:F1}, ground band past the column edge along +x: coarse {4}, fine {5}", wideId, wide.R, wide.X, wide.Z, Band(contact.Window, contact.Data, wide.X, wide.Z, wide.R), Band(contact.FineWindow, contact.FineData, wide.X, wide.Z, wide.R));
        }

        static System.Collections.IEnumerator ContactPair(Camera cam, string dir, string name)
        {
            Shot(cam, null, "warmup");
            Shot(cam, dir, name);
            var fineUV = Shader.GetGlobalVector("_StabbyContactFineUV");
            Shader.SetGlobalVector("_StabbyContactFineUV", Vector4.zero);
            for (var w = Settle(30); w.MoveNext();) yield return null;
            Shot(cam, null, "warmup");
            Shot(cam, dir, name + "-coarse");
            Shader.SetGlobalVector("_StabbyContactFineUV", fineUV);
            for (var w = Settle(10); w.MoveNext();) yield return null;
        }

        static string Band(ContactWindow win, Unity.Collections.NativeArray<byte> data, float x, float z, float r)
        {
            const int Res = ContactFieldSystem.Res;
            int tj = (int)((z - win.Z0) / win.TexelM), ti = (int)((x + r - win.X0) / win.TexelM);
            if (tj < 0 || tj >= Res || ti < 0 || ti >= Res) return "outside";
            int n = 0;
            var bytes = new List<string>();
            for (int i = ti; i < Res && data[4 * (tj * Res + i)] >= 13; i++, n++)
                if (bytes.Count < 12) bytes.Add(data[4 * (tj * Res + i)].ToString());
            return string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:F2} m at {1:F3} m texels [{2}]", n * win.TexelM, win.TexelM, string.Join(" ", bytes));
        }
    }
}
