# Animated Mountain Shrine

> **In testing · 0.2.31** — This pre-release may contain bugs. Use a separate profile and [report issues on GitHub](https://github.com/icejaw/AnimatedMountainShrine/issues) with your mod list and steps to reproduce.

Adds a stone pedestal, a clenching hand and a lightning effect to Risk of Rain 2’s Shrine of the Mountain. The pedestal is visible before activation. The hand sits on a slightly raised square with an outward bevel. On sandy and snowy stages the buildup in the palm moves with the wrist, while a low drift follows the terrain around the foot of the pedestal. On both variants, a broad spill rounds the front lip of the slab and a narrower one crosses the back. Both fan out at ground level. The slab retains its chipped corner and a few nicks along the edges. The stone has a mottled grain, lighter worn edges and darker patches near the ground. The walls run straight down from the slab, with one broad recess between the corner supports on each side.

On the final purchase, the fingers and thumb make three small attempts to close. The thumb pivots inward from the palm on each pull, carrying its claw along without bending the tip. Each pull catches briefly, then relaxes partway. Each attempt leaves the hand slightly more curled. The third pull is quicker. After a 100-millisecond pause the hand snaps shut, with the thumb landing last. The three claws converge lower on the palm toward the thumb while the knuckles stay apart. The thumb turns slightly as it curls, bringing the inside of its claw alongside the middle finger. The fingers close in 0.69 seconds. During the last 60 milliseconds of the snap, the hand dips 0.115 model units into the pedestal and tilts forward 4 degrees toward the thumb. It holds that pose. The pedestal and collision box stay fixed.

## Crimson flash

Targeting keeps the normal gold outline on the hand and pedestal. After activation small arcs follow the moving claws. Lightning rises from the knuckles as the fingers snap inward at 0.61 seconds. At 0.65 seconds the eyes light up and lightning traces the skull from the jaw up both horns. The skull stays at 50% scale with 90% peak opacity.

At 0.64 seconds the shrine flashes crimson. Faint patches of plasma travel across the fingers as short arcs curl around the fist. The rim of the pedestal catches the flash. The white flash fades quickly, leaving a soft red glow on the stone and above the knuckles. The glow fades over the last 75 milliseconds of the skull’s hold and disappears at 0.93 seconds.

The horns meet and the skull flares when the fist closes at 0.69 seconds. Sparks scatter where the three claws meet the palm. The connecting bolts and arcs across the face clear within 80 milliseconds of impact. The complete skull stays visible for 240 milliseconds after impact. Two progressively smaller sets of red fragments flicker back, separated by a brief gap. The last skull fragments disappear at 1.086 seconds. The temporary effect ends after 1.77 seconds. The fist stays closed.

When the fist closes at 0.69 seconds, three stone chips per side tumble in low arcs close to the slab and footing. A small spark breaks away from the largest chip on each side and fades within 0.2 seconds. A fine red arc runs down each corner and briefly along the ground. These arcs fade within a quarter second of the snap. The chips disappear as they fall.

The effect runs locally on each client with the mod installed. It adds no attacks, network messages, sounds or overhead strikes. The original shrine use effect still plays. The flat skull faces each gameplay camera and respects depth, so walls can obscure it.

## Try the prototype

Put `bin/Release/netstandard2.1/AnimatedMountainShrine.dll` in the active profile's `BepInEx/plugins` folder and restart the game. Requires BepInEx 5 with HarmonyX. The DLL includes both pedestal textures. Remove it to uninstall.

Check for three small twitches, a pause and a fast snap. The red glow should last until the skull breaks apart, without a red outline on the shrine. Move around the fist and check that the skull faces the camera, both arcs start on the hand and the effect clears. Check the pedestal on standard, sandy and snowy Mountain shrines, including on slopes. View the footing from downhill and check for gaps under the drift and both spills. Compare with a level spawn on the same stage. Watch the coating during the dip and check that the upper layer stays on the raised square and the lower drift stays on the ground. Check that the front and rear spills stay attached during the dip, match the local sand or snow, and are absent on uncoated shrines. Aim at the shrine and verify the gold outline includes the pedestal and disappears with the hand highlight. Activate it and verify that only the used shrine closes. The floating symbol should keep its original spacing above the hand. The collision box, sounds, effects and purchase behavior should stay vanilla. For a multiplayer test, check the animation on both the host and a joining client that already has the mod installed before activation. A client joining after activation can miss the clench.

## Build

Run `dotnet build -c Release` in this directory. The output is `bin/Release/netstandard2.1/AnimatedMountainShrine.dll`. Set `ROR2_MANAGED_DIR` to the game's `Risk of Rain 2_Data/Managed` folder if the default Linux Steam path differs.

The source includes the finished maps in `Textures/`. To change the stone pattern, edit `tools/bake_stone.py`, run `python3 tools/bake_stone.py` with NumPy and Pillow available, then rebuild the DLL. The normal build uses the existing PNGs and requires no Python installation.

## Pedestal

`Pedestal.cs` builds a single shared mesh at runtime. A postfix on `ShrineBossBehavior.Start` adds a child renderer that uses the existing shrine material. On the host or in solo play, a second check one frame after a successful Director spawn sets up any Mountain shrine that missed initialization. Both paths check for an existing clench component to avoid adding the pedestal or lifting the symbol twice. `StoneTexture.cs` loads the embedded 1024 × 1024 color and normal maps once and sets them on the pedestal renderer with a material property block. The pedestal suppresses the hand’s projected blood layer so the raised top shows weathered stone. The hand keeps its original textures. The normal map uses linear sampling, with X in alpha and Y in green. The atlas separates the slab, straight walls and dark inset panels. Its layout is shared by `Pedestal.AtlasUV` and the texture generator. The pedestal adds no collider. The hand shares a transform with the collision box and terrain layers, so the plugin raises the rendered vertices by 0.935 local units and keeps the original pose calculations in model space. The floating symbol rises by the same amount to preserve the gap above the tallest claw. The collision box and interaction point remain in place.

The model uses local Z for height. The footing extends below nominal ground (0.32) and the outer rim is at 1.20. The 2.39 × 2.39 seat rises 0.055 units above the rim to 1.255. Before activation the wrist’s original ground line sits level with the seat. The slab measures 2.82 by 2.82 local units and is 0.235 units thick at the rim. The chips are modeled directly in the mesh. The pedestal has 204 triangles and uses no mesh data from the Shrine of Chance. The wrist stays inside the raised square as it dips and tilts.

On both coated variants, the original 304-vertex `ShrineBossSand` child spans the palm and the ground. The plugin reshapes a shared copy around the wrist pivot, narrowing the outer skirt to fit the seat. Each instance uses its own shrine’s sand or snow material and follows the hand’s final dip and pitch. The original child uses a second shared mesh, widened and flattened around the footing. At placement, `GroundFit` samples the world beneath a 9 × 9 grid in model space. The downhill side gets a per-shrine copy with the buried edge lowered to follow the ground. The adjustment tapers to zero at the underside of the slab. On level ground the shrine keeps the shared mesh. Missing samples leave the corresponding grid points at their original height, so sheer drops and overhangs can still expose an edge.

## Mesh notes

The hand starts at `Base/mdlShrineBoss` in the prefab. RoR2 can detach it during startup, so the mod follows the shrine’s `ModelLocator.modelTransform` reference and falls back to searching the hierarchy. To test both startup orders, compare naturally generated shrines with ones placed after the stage loads. Each should have one pedestal and a single clench on purchase. Both readable meshes have one submesh, 1,544 triangles and 783 distinct vertex positions. Neither has bones or blend shapes. Each digit meets the palm at eight coincident positions. Pinning the roots and bending from the original positions keeps those seams closed. The plugin follows edge loops out from the palm and rotates each cross-section as a rigid unit. It also preserves the distance between neighboring section centers. The four loops of each band move together so the ring stays rigid. The sandy and snowy versions share the same vertex layout and use a separate surface layer near the base.

| Mesh | Middle | Tall | Short | Palm | Thumb |
| --- | --- | --- | --- | --- | --- |
| ShrineBossMesh | 0–162 | 163–325 | 326–506 | 507–728 | 729–900 |
| ShrineBossMeshSandy | 0–170 | 171–342 | 343–541 | 615–836 | 542–614 and 837–953 |

Ranges are inclusive and specific to the inspected game build. Recheck the ranges and loop counts if the game changes the mesh. The closed-pose guides in HandPose.cs control each finger up to the base of its claw. The thumb turns 11.8° around the vertical axis near its band. An extra bend around the band brings more of the thumb alongside the middle finger while preserving the claw’s angle of curl. The last two segments of every digit rotate together to preserve the original hook. Each segment takes its length from the original mesh. Meshes with unexpected names or counts are skipped. The plugin animates its own per-instance copy of the game’s hand mesh. It also recognizes Unity instance and clone suffixes on the two supported mesh names.

## Activation and highlighting

The solo or host purchase event (`onDetailedPurchaseServer`) runs after the shrine adds its stack. The mod also checks for the floating symbol disappearing or the shrine becoming unpingable, so clients can respond without running the host event. Each shrine closes once. Look for `[AnimatedMountainShrine]` in the profile’s `BepInEx/LogOutput.log` to see readiness, the trigger that started the clench and completion.

When the game submits the hand to `OutlineHighlight.AddHighlight`, the mod submits its pedestal in the same color. This preserves the original targeting and proximity checks.


## Effect implementation

`CrimsonEffect.cs` creates one temporary, depth-tested mesh and material per activation. The scene camera callback rebuilds the effect in local space using that camera’s right and up directions. The component releases its callbacks and render resources when the effect ends or the shrine is disabled or destroyed.

`EffectGeometry.cs` builds the mesh from the displayed hand vertices, pedestal and a mirrored outline. The coordinates in `Half` and `Eye` follow `Art/Skull/HybridOutline.svg`. Update those coordinates if changing the artwork. The effect does not need an external sprite sheet. The paired indices in `Build` select matching points on the regular and coated meshes. Recheck those indices if the game changes its models.

`BaseImpact.cs` shares the discharge mesh and uses the pedestal’s local dimensions. Each chip follows a short ballistic path and spins about a fixed axis. Its faces are shaded individually. The sparks and chips are cosmetic and use no physics objects. The ground arcs follow the shrine's local ground plane, so uneven terrain can hide them.
