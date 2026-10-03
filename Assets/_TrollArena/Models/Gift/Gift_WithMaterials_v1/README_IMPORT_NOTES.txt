Gift collectible — repaired material/texture export
=====================================================

WHAT TO SEND / IMPORT
----------------------
Send or import the entire "Gift_WithMaterials_v1" folder as a unit:

  Gift.fbx            <- the model + rig-free mesh + baked spin/bob animation + materials
  Gift_BaseColor.png  <- base color / albedo map (sRGB)
  Gift_Roughness.png  <- roughness map (Non-Color / linear)
  Gift_Normal.jpg      <- tangent-space normal map (Non-Color / linear)
  Gift_preview.png    <- reference screenshot of the correct textured appearance
  README_IMPORT_NOTES.txt <- this file

Gift.fbx already has all three textures EMBEDDED in the binary file, so most
importers (including Unity) will show the correct materials immediately with
just Gift.fbx. The three PNG/JPG files are included alongside as a fallback
for any importer/pipeline step that does not read embedded FBX textures, or
if textures ever need to be re-linked manually — keep them in the same
folder as Gift.fbx, next to it (relative path, no absolute C:\Model paths
are referenced).

There is no metallic texture: the metallic channel is a flat 0.0 everywhere
in the source asset (fully non-metallic), so it's baked in as a plain
material constant instead of a redundant all-black image.

WHAT WAS WRONG WITH THE OLD C:/Model/InGame/Gift.fbx
-----------------------------------------------------
The source material in Gift.blend drives Roughness and Metallic from a single
packed "ORM" texture (Image_1) via a Separate Color node (Roughness = Green
channel, Metallic = Blue channel). Blender's FBX exporter does not know how
to translate a Separate-Color-driven channel-packed texture into FBX's
material model, so it silently dropped that entire texture and both the
Roughness and Metallic connections on export — while Base Color and the
Normal Map (which use simple, direct, one-texture-to-one-input links)
exported fine. The result was a Gift.fbx with only 2 of the 3 required maps,
which reads as "missing materials/textures" in most viewers/importers.

Gift.jpg (sitting loose in C:/Model/InGame) was checked and confirmed to NOT
be referenced anywhere in the Gift.blend material — it is only a reference/
preview image, not an actual texture input. It was not used in this fix.

THE FIX
-------
- Duplicated the material (the original Gift.blend file was never modified
  or re-saved) and rebuilt the Roughness/Metallic side with FBX-compatible
  connections: a new standalone Roughness texture (extracted from the
  original ORM texture's Green channel) wired directly into the Principled
  BSDF's Roughness input, and Metallic set as a plain 0.0 scalar (since the
  source Blue channel is uniformly 0 anyway).
- Base Color and the Normal Map were left exactly as in the source — they
  already exported correctly.
- Re-exported with both texture embedding AND loose copies alongside the
  FBX, baked per-frame animation (same settings that produced the approved
  Gift.fbx previously), Z-up -> Y-up axis conversion for Unity.

VERIFICATION PERFORMED
-----------------------
Re-imported Gift_WithMaterials_v1/Gift.fbx into a clean, empty Blender scene
and confirmed:
  - Exactly one mesh object (no extra cameras/lights/reference meshes).
  - Material has Base Color (sRGB), Roughness (Non-Color) textures linked,
    Normal Map linked, Metallic = 0.0 constant — matches the approved source
    material's actual appearance under Material Preview shading.
  - Animation: 120 baked keyframes, rotation sweeps 0deg-714deg (the same
    6deg/frame constant spin), bob amplitude +/-0.03999 units on Z — identical
    to the previously approved baked animation. Frame range, scale (1,1,1),
    and mesh dimensions (0.865 x 0.847 x 1.000) all unchanged.
  - This was checked only in Blender's own importer/viewport. Actual import
    into Unity (or any other game engine) has NOT been tested as part of
    this fix.

ORIGINAL FILES
---------------
C:/Model/InGame/Gift.blend and C:/Model/InGame/Gift.fbx were left completely
untouched by this repair; this new folder is a separate, additional export.
