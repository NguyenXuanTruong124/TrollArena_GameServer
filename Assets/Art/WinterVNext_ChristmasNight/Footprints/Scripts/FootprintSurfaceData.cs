// Winter VNext footprints: baked copy of the VISUAL snow ground (world-space triangles + snow flag).
// Baked in the editor (FootprintSurfaceBaker) so runtime needs no readable meshes, no colliders, no extra scene.
using UnityEngine;

namespace TrollArena.WinterVNext.Footprints
{
    public class FootprintSurfaceData : ScriptableObject
    {
        public Vector3[] vertices;   // 3 per triangle, world space
        public byte[] snow;          // 1 = snow material (prints allowed), 0 = rock / frost / basin (denied)
        public string[] sources;     // renderer paths + material names used for the bake (documentation)
        public Bounds bounds;
        public int TriangleCount => snow == null ? 0 : snow.Length;
    }
}
