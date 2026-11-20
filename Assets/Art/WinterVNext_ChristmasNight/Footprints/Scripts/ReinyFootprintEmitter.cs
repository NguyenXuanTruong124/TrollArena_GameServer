// Winter VNext footprints V1 - per-character emitter (added at runtime by FootprintSystem; never on a prefab).
// Foot-contact detection from the animated Foot.L / Foot.R bones (calibrated 2026-11-13: contact ~0.25 m above
// ground, swing peak ~0.37-0.39 m for walk and sprint). A plant fires when a foot that has lifted >= liftDelta
// returns to within plantDelta of its learned rest height while the Animator reports Grounded and moving.
// Read-only use of the Animator ("Grounded", "Speed"); no gameplay component is referenced or modified.
using UnityEngine;

namespace TrollArena.WinterVNext.Footprints
{
    [DefaultExecutionOrder(1000)] // after animation + visual interpolation
    public class ReinyFootprintEmitter : MonoBehaviour
    {
        public float liftDelta = 0.06f;
        public float plantDelta = 0.025f;
        public float minMoveSpeedParam = 0.15f;
        public float alternationTimeout = 0.45f;

        Animator anim;
        Transform footL, footR, root;
        int hashGrounded, hashSpeed;
        bool hasSpeed;
        int owner;
        struct FootState { public float rest; public bool lifted; public Vector3 lastPrint; public float lastTime; }
        FootState sl, sr;
        int lastFoot = -1; float lastPlantTime = -10f;
        Vector3 prevRoot; Vector3 vel;
        static readonly RaycastHit[] hits = new RaycastHit[8];

        public static bool IsCompatible(Animator a)
        {
            if (a == null || a.runtimeAnimatorController == null) return false;
            if (FindDeep(a.transform, "Foot.L") == null || FindDeep(a.transform, "Foot.R") == null) return false;
            foreach (var p in a.parameters) if (p.name == "Grounded" && p.type == AnimatorControllerParameterType.Bool) return true;
            return false;
        }

        static Transform FindDeep(Transform t, string n)
        {
            if (t.name == n) return t;
            for (int i = 0; i < t.childCount; i++) { var r = FindDeep(t.GetChild(i), n); if (r) return r; }
            return null;
        }

        void Awake()
        {
            anim = GetComponent<Animator>();
            footL = FindDeep(transform, "Foot.L"); footR = FindDeep(transform, "Foot.R");
            root = transform.root;
            owner = root.GetInstanceID();
            hashGrounded = Animator.StringToHash("Grounded"); hashSpeed = Animator.StringToHash("Speed");
            foreach (var p in anim.parameters) if (p.name == "Speed") hasSpeed = true;
            sl.rest = sr.rest = 0.255f; sl.lastTime = sr.lastTime = -10f;
            prevRoot = transform.position;
        }

        void LateUpdate()
        {
            var sys = FootprintSystem.Instance;
            if (sys == null || footL == null || footR == null) return;
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            Vector3 v = (transform.position - prevRoot) / dt; prevRoot = transform.position; v.y = 0;
            vel = Vector3.Lerp(vel, v, 0.3f);
            bool grounded = anim.GetBool(hashGrounded);
            float speed = hasSpeed ? anim.GetFloat(hashSpeed) : vel.magnitude / 5f;
            Step(sys, ref sl, footL, 0, grounded, speed);
            Step(sys, ref sr, footR, 1, grounded, speed);
        }

        void Step(FootprintSystem sys, ref FootState s, Transform foot, int side, bool grounded, float speed)
        {
            Vector3 fp = foot.position;
            if (!GroundUnder(fp, out RaycastHit hit)) return;
            float h = fp.y - hit.point.y;
            bool moving = speed > minMoveSpeedParam;
            if (grounded && !moving) { s.rest = Mathf.Lerp(s.rest, Mathf.Clamp(h, 0.12f, 0.40f), 0.1f); s.lifted = false; return; }
            if (!grounded) { s.lifted = true; return; } // airborne: never print; landing counts as a plant
            if (h > s.rest + liftDelta) { s.lifted = true; return; }
            if (!(s.lifted && h < s.rest + plantDelta)) return;
            s.lifted = false;

            // --- a plant happened; now gates ---
            float now = Time.time;
            if (lastFoot == side && now - lastPlantTime < alternationTimeout) { FootprintSystem.Reject("alternation"); return; }
            float minStride = Mathf.Lerp(0.30f, 0.50f, Mathf.Clamp01(speed));
            if ((fp - s.lastPrint).sqrMagnitude < minStride * minStride && now - s.lastTime < 1.5f) { FootprintSystem.Reject("spacing"); return; }
            lastFoot = side; lastPlantTime = now;
            if (!sys.WithinRemoteBudget(fp)) { FootprintSystem.Reject("distanceCull"); return; }
            if (sys.IsDeniedCollider(hit.collider)) { FootprintSystem.Reject("deniedCollider:" + hit.collider.name); return; }
            if (!sys.QueryVisual(fp.x, fp.z, hit.point.y + 0.5f, out float vy, out Vector3 vn, out bool snow)) { FootprintSystem.Reject("noVisualSurface"); return; }
            if (Mathf.Abs(vy - hit.point.y) > sys.maxVisualColliderGap) { FootprintSystem.Reject("visualColliderGap"); return; }
            if (!snow) { FootprintSystem.Reject("notSnowMaterial"); return; }
            if (vn.y < sys.minNormalY) { FootprintSystem.Reject("steep"); return; }
            if (Overhead(fp)) { FootprintSystem.Reject("covered(cave/overhang)"); return; }

            Vector3 dir = vel.sqrMagnitude > 0.25f ? vel.normalized : Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            Vector3 fwd = Vector3.ProjectOnPlane(dir, vn).normalized;
            Vector3 pos = new Vector3(fp.x, vy, fp.z) + fwd * 0.03f;
            sys.Place(owner, pos, fwd, vn, side == 1, side == 0 ? "L" : "R");
            s.lastPrint = fp; s.lastTime = now;
        }

        bool GroundUnder(Vector3 fp, out RaycastHit best)
        {
            best = default;
            int n = Physics.RaycastNonAlloc(fp + Vector3.up * 0.6f, Vector3.down, hits, 2.0f, ~0, QueryTriggerInteraction.Ignore);
            float bd = float.MaxValue; bool ok = false;
            for (int i = 0; i < n; i++)
            {
                var c = hits[i].collider;
                if (c is CharacterController || c.transform.root == root) continue;
                if (hits[i].distance < bd) { bd = hits[i].distance; best = hits[i]; ok = true; }
            }
            return ok;
        }

        bool Overhead(Vector3 fp)
        {
            var sys = FootprintSystem.Instance;
            int n = Physics.RaycastNonAlloc(fp + Vector3.up * 2.2f, Vector3.up, hits, sys.overheadCheck, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) { var c = hits[i].collider; if (c is CharacterController || c.transform.root == root) continue; return true; }
            return false;
        }
    }
}
