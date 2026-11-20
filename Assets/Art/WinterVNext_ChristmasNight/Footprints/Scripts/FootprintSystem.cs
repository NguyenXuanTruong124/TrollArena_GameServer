// Winter VNext footprints V1 - scene-level system (client-side, visual only).
// - Auto-attaches a ReinyFootprintEmitter to every Animator that has Foot.L / Foot.R bones and a "Grounded" parameter
//   (local AND remote player visuals). Nothing is added to prefabs; no gameplay script is referenced.
// - Snow test uses a baked copy of the visual ground (FootprintSurfaceData) through an XZ grid: no colliders, no extra scene.
// - All prints are one dynamic mesh = one draw call. Ring buffer with bounded count and lifetime.
// - No network traffic: every client derives prints from the player visuals it renders.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TrollArena.WinterVNext.Footprints
{
    [DefaultExecutionOrder(900)]
    public class FootprintSystem : MonoBehaviour
    {
        public static FootprintSystem Instance { get; private set; }

        [Header("Data")]
        public FootprintSurfaceData surface;
        public Material material;

        [Header("Budget")]
        [Range(16, 512)] public int maxPrints = 192;
        public float lifetime = 12f;
        public float fadeTime = 3f;
        [Range(8, 128)] public int maxPrintsPerCharacter = 64;
        public float remoteCullDistance = 30f;

        [Header("Shape")]
        public Vector2 printSize = new Vector2(0.28f, 0.36f); // width, length (m)
        public float surfaceLift = 0.018f;

        [Header("Surface rules")]
        [Tooltip("Collider path substrings (main physics, under the foot) that never get prints.")]
        public string[] denyColliderSubstrings = { "Ice_Platform", "Floe", "Lake_Fall", "Lake_Water", "Crate", "Rock", "R2_2_", "Bench", "Fence", "Lab" };
        public float minNormalY = 0.75f;
        public float maxVisualColliderGap = 0.35f;
        public float overheadCheck = 7f;

        [Header("Debug / QA")]
        public bool logEvents;
        public static readonly List<string> EventLog = new List<string>();
        public static readonly Dictionary<string, int> RejectCounts = new Dictionary<string, int>();
        public int LivePrints { get; private set; }
        public int TotalPlaced { get; private set; }

        struct Print { public Vector3 p, fwd, nrm; public bool mirror; public float born; public int owner; public bool alive; }
        Print[] ring;
        int head;
        Mesh mesh;
        Vector3[] verts; Vector2[] uvs; Color32[] cols; int[] tris;
        bool dirty;
        float nextFadeRebuild, nextScan;
        readonly Dictionary<int, int> perOwner = new Dictionary<int, int>();

        // grid over baked triangles (XZ)
        const float Cell = 2f;
        Dictionary<long, List<int>> grid;
        Vector3[] tv; byte[] tsnow;

        void Awake()
        {
            if (Application.isBatchMode || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) { enabled = false; return; } // server/headless: off
            if (Instance != null && Instance != this) { Destroy(this); return; }
            Instance = this;
            ring = new Print[maxPrints];
            int vc = maxPrints * 4;
            verts = new Vector3[vc]; uvs = new Vector2[vc]; cols = new Color32[vc]; tris = new int[maxPrints * 6];
            for (int i = 0; i < maxPrints; i++)
            {
                int v = i * 4, t = i * 6;
                tris[t] = v; tris[t + 1] = v + 2; tris[t + 2] = v + 1; tris[t + 3] = v + 1; tris[t + 4] = v + 2; tris[t + 5] = v + 3;
            }
            mesh = new Mesh { name = "VNextFootprints" };
            mesh.MarkDynamic();
            mesh.vertices = verts; mesh.uv = uvs; mesh.colors32 = cols; mesh.triangles = tris;
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 2000f);
            var go = new GameObject("FootprintMesh");
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = material; mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            BuildGrid();
        }

        void OnDestroy() { if (Instance == this) Instance = null; if (mesh) Destroy(mesh); }

        void BuildGrid()
        {
            grid = new Dictionary<long, List<int>>();
            if (surface == null || surface.vertices == null) return;
            tv = surface.vertices; tsnow = surface.snow;
            for (int t = 0; t < tsnow.Length; t++)
            {
                Vector3 a = tv[t * 3], b = tv[t * 3 + 1], c = tv[t * 3 + 2];
                int x0 = Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x)) / Cell), x1 = Mathf.FloorToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x)) / Cell);
                int z0 = Mathf.FloorToInt(Mathf.Min(a.z, Mathf.Min(b.z, c.z)) / Cell), z1 = Mathf.FloorToInt(Mathf.Max(a.z, Mathf.Max(b.z, c.z)) / Cell);
                if ((x1 - x0 + 1) * (z1 - z0 + 1) > 400) continue; // skip giant skirt triangles
                for (int x = x0; x <= x1; x++)
                    for (int z = z0; z <= z1; z++)
                    {
                        long k = ((long)x << 32) ^ (uint)z;
                        if (!grid.TryGetValue(k, out var l)) grid[k] = l = new List<int>(8);
                        l.Add(t);
                    }
            }
        }

        /// Highest visual-surface hit at (x,z) below maxY. Returns false if none.
        public bool QueryVisual(float x, float z, float maxY, out float y, out Vector3 normal, out bool snow)
        {
            y = float.NegativeInfinity; normal = Vector3.up; snow = false;
            if (grid == null) return false;
            long k = ((long)Mathf.FloorToInt(x / Cell) << 32) ^ (uint)Mathf.FloorToInt(z / Cell);
            if (!grid.TryGetValue(k, out var l)) return false;
            bool found = false;
            foreach (int t in l)
            {
                Vector3 a = tv[t * 3], b = tv[t * 3 + 1], c = tv[t * 3 + 2];
                float d = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                if (Mathf.Abs(d) < 1e-8f) continue;
                float w1 = ((b.z - c.z) * (x - c.x) + (c.x - b.x) * (z - c.z)) / d;
                float w2 = ((c.z - a.z) * (x - c.x) + (a.x - c.x) * (z - c.z)) / d;
                float w3 = 1f - w1 - w2;
                if (w1 < -1e-4f || w2 < -1e-4f || w3 < -1e-4f) continue;
                float h = w1 * a.y + w2 * b.y + w3 * c.y;
                if (h > maxY || h <= y) continue;
                var n = Vector3.Cross(b - a, c - a).normalized; if (n.y < 0) n = -n;
                y = h; normal = n; snow = tsnow[t] != 0; found = true;
            }
            return found;
        }

        public static void Reject(string reason)
        {
            RejectCounts[reason] = RejectCounts.TryGetValue(reason, out var c) ? c + 1 : 1;
        }

        public bool IsDeniedCollider(Collider c)
        {
            if (c == null) return true;
            string n = c.name;
            var p = c.transform.parent;
            string pn = p ? p.name : "";
            foreach (var s in denyColliderSubstrings) if (n.Contains(s) || pn.Contains(s)) return true;
            return false;
        }

        public bool WithinRemoteBudget(Vector3 p)
        {
            var cam = Camera.main;
            return cam == null || (cam.transform.position - p).sqrMagnitude <= remoteCullDistance * remoteCullDistance;
        }

        public void Place(int owner, Vector3 pos, Vector3 fwd, Vector3 normal, bool mirror, string tag)
        {
            if (perOwner.TryGetValue(owner, out int n) && n >= maxPrintsPerCharacter)
            {
                // recycle this owner's oldest print
                int oldest = -1; float ob = float.MaxValue;
                for (int i = 0; i < ring.Length; i++) if (ring[i].alive && ring[i].owner == owner && ring[i].born < ob) { ob = ring[i].born; oldest = i; }
                if (oldest >= 0) Kill(oldest);
            }
            if (ring[head].alive) Kill(head);
            ring[head] = new Print { p = pos, fwd = fwd, nrm = normal, mirror = mirror, born = Time.time, owner = owner, alive = true };
            perOwner[owner] = (perOwner.TryGetValue(owner, out int m) ? m : 0) + 1;
            head = (head + 1) % ring.Length;
            LivePrints++; TotalPlaced++; dirty = true;
            if (logEvents && EventLog.Count < 5000)
                EventLog.Add($"{Time.time:F3}\t{owner}\t{tag}\t{pos.x:F3}\t{pos.y:F3}\t{pos.z:F3}\t{normal.y:F3}\t{fwd.x:F3}\t{fwd.z:F3}");
        }

        void Kill(int i)
        {
            if (!ring[i].alive) return;
            ring[i].alive = false; LivePrints--;
            if (perOwner.TryGetValue(ring[i].owner, out int n)) perOwner[ring[i].owner] = Mathf.Max(0, n - 1);
            dirty = true;
        }

        void Update()
        {
            // attach emitters to new character visuals (local + remote), 1 Hz
            if (Time.unscaledTime >= nextScan)
            {
                nextScan = Time.unscaledTime + 1f;
                foreach (var a in FindObjectsByType<Animator>(FindObjectsSortMode.None))
                {
                    if (a.GetComponent<ReinyFootprintEmitter>() != null) continue;
                    if (!ReinyFootprintEmitter.IsCompatible(a)) continue;
                    a.gameObject.AddComponent<ReinyFootprintEmitter>();
                }
            }
            float now = Time.time;
            bool fading = false;
            for (int i = 0; i < ring.Length; i++)
            {
                if (!ring[i].alive) continue;
                float age = now - ring[i].born;
                if (age >= lifetime) Kill(i);
                else if (age > lifetime - fadeTime) fading = true;
            }
            if (dirty || (fading && now >= nextFadeRebuild)) { Rebuild(now); nextFadeRebuild = now + 0.1f; dirty = false; }
        }

        void Rebuild(float now)
        {
            float hw = printSize.x * 0.5f, hl = printSize.y * 0.5f;
            for (int i = 0; i < ring.Length; i++)
            {
                int v = i * 4;
                if (!ring[i].alive) { verts[v] = verts[v + 1] = verts[v + 2] = verts[v + 3] = Vector3.zero; cols[v] = cols[v + 1] = cols[v + 2] = cols[v + 3] = new Color32(255, 255, 255, 0); continue; }
                var pr = ring[i];
                Vector3 f = pr.fwd, r = Vector3.Cross(pr.nrm, f).normalized;
                Vector3 c = pr.p + pr.nrm * surfaceLift;
                verts[v] = c - r * hw - f * hl; verts[v + 1] = c + r * hw - f * hl; verts[v + 2] = c - r * hw + f * hl; verts[v + 3] = c + r * hw + f * hl;
                float u0 = pr.mirror ? 1f : 0f, u1 = 1f - u0;
                uvs[v] = new Vector2(u0, 0); uvs[v + 1] = new Vector2(u1, 0); uvs[v + 2] = new Vector2(u0, 1); uvs[v + 3] = new Vector2(u1, 1);
                float age = now - pr.born;
                float a = Mathf.Clamp01((lifetime - age) / Mathf.Max(0.01f, fadeTime));
                byte ab = (byte)(255 * a);
                cols[v] = cols[v + 1] = cols[v + 2] = cols[v + 3] = new Color32(255, 255, 255, ab);
            }
            mesh.vertices = verts; mesh.uv = uvs; mesh.colors32 = cols;
        }

        public static void ClearDebug() { EventLog.Clear(); RejectCounts.Clear(); }
    }
}
