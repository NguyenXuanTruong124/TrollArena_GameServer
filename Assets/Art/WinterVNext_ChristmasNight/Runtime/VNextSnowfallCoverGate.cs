// Winter VNext Pass 2A: hides the world snowfall while the gameplay camera is under rock (cave / overhang).
// The snowfall emitter is a 110 x 130 m box above the island with no collision, so flakes fell through the mountain
// into the cave. Cheap fix: one upward raycast from the camera per 0.2 s, with hysteresis; renderer toggle + fade.
// Visual only. No gameplay reference. Place on the same GameObject as the snowfall ParticleSystem (or assign it).
using UnityEngine;

namespace TrollArena.WinterVNext
{
    public class VNextSnowfallCoverGate : MonoBehaviour
    {
        public ParticleSystem snowfall;
        public float checkInterval = 0.2f;
        public float coverDistance = 25f;
        [Tooltip("Seconds the camera must stay covered / uncovered before the state flips.")]
        public float hysteresis = 0.35f;

        ParticleSystemRenderer psr;
        float nextCheck, stateSince;
        bool covered, pending;
        static readonly RaycastHit[] hits = new RaycastHit[6];
        public bool IsCovered => covered;

        void Awake()
        {
            if (snowfall == null) snowfall = GetComponent<ParticleSystem>();
            if (snowfall != null) psr = snowfall.GetComponent<ParticleSystemRenderer>();
        }

        void LateUpdate()
        {
            if (psr == null || Time.unscaledTime < nextCheck) return;
            nextCheck = Time.unscaledTime + checkInterval;
            var cam = Camera.main; if (cam == null) return;
            bool hit = false;
            int n = Physics.RaycastNonAlloc(cam.transform.position, Vector3.up, hits, coverDistance, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) if (!(hits[i].collider is CharacterController)) { hit = true; break; }
            if (hit != pending) { pending = hit; stateSince = Time.unscaledTime; }
            if (pending != covered && Time.unscaledTime - stateSince >= hysteresis)
            {
                covered = pending;
                psr.enabled = !covered;
            }
        }

        void OnDisable() { if (psr != null) psr.enabled = true; }
    }
}
