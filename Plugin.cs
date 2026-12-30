using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine.Networking;
using BepInEx;
using HarmonyLib;
using RoR2;
using UnityEngine;

namespace AnimatedMountainShrine;

[BepInPlugin(Id, "Animated Mountain Shrine", "0.2.31")]
[BepInProcess("Risk of Rain 2.exe")]
public sealed class Plugin : BaseUnityPlugin
{
    private const string Id = "com.icejaw.mountainclench";
    private readonly Harmony patches = new(Id);

    private static Mesh? pedestal;
    private static Mesh? wristCover;
    private static Mesh? groundDrift;

    private void Awake()
    {
        if (Application.isBatchMode) return;

        var start = AccessTools.DeclaredMethod(typeof(ShrineBossBehavior), "Start");
        if (start != null) patches.Patch(start, postfix: new HarmonyMethod(typeof(Plugin), nameof(AddPedestal)));
        else Logger.LogWarning("Missing ShrineBossBehavior.Start. Only server spawn checks are available.");
        SpawnCard.onSpawnedServerGlobal += OnSpawned;

        // Both targeting and proximity highlighting submit the hand here.
        // Leave the single renderer reference intact for the proximity path.
        var outline = AccessTools.DeclaredMethod(typeof(OutlineHighlight), "AddHighlight",
            new[] { typeof(Renderer), typeof(Color) });
        if (outline != null) patches.Patch(outline, postfix: new HarmonyMethod(typeof(Plugin), nameof(OutlineBase)));
        else Logger.LogWarning("Missing OutlineHighlight.AddHighlight. Skipping the pedestal outline.");
    }

    internal static readonly Dictionary<Renderer, Renderer> Pedestals = new();

    private static void OutlineBase(OutlineHighlight __instance, Renderer __0, Color __1)
    {
        // Only hand renderers are keys. Submitting the base never matches again.
        if (__0 is not null && Pedestals.TryGetValue(__0, out var stone) && stone)
            __instance.AddHighlight(stone, __1);
    }

    private void OnDestroy()
    {
        SpawnCard.onSpawnedServerGlobal -= OnSpawned;
        patches.UnpatchSelf();
        Pedestals.Clear();
        if (pedestal) Destroy(pedestal);
        if (wristCover) Destroy(wristCover);
        if (groundDrift) Destroy(groundDrift);
        StoneTexture.Release();
    }

    // Director spawns can also occur after the stage has finished populating.
    // Let the normal Start hook run first, including on a host.
    private void OnSpawned(SpawnCard.SpawnResult result)
    {
        if (!result.success || !result.spawnedInstance) return;
        var boss = result.spawnedInstance.GetComponent<ShrineBossBehavior>();
        if (boss) StartCoroutine(CheckPlacement(boss));
    }

    private static IEnumerator CheckPlacement(ShrineBossBehavior boss)
    {
        yield return null;
        if (!boss || boss.GetComponent<Clench>()) yield break;
        Debug.Log($"[AnimatedMountainShrine] Checking late placement of {boss.name} {boss.GetInstanceID()}.");
        AddPedestal(boss);
    }

    // Unity may have made an instance before we receive the mesh. Still
    // require the known asset name and exact vertex layout for the hand.
    private static readonly string[] MeshSuffixes = { " (Instance)", " Instance", "(Clone)" };

    private static string AssetName(Mesh mesh)
    {
        string name = mesh.name;
        foreach (var suffix in MeshSuffixes)
            if (name.EndsWith(suffix, StringComparison.Ordinal))
                return name.Substring(0, name.Length - suffix.Length);
        return name;
    }

    private static bool Supported(Mesh? mesh) =>
        mesh && mesh!.isReadable && HandPose.Supports(AssetName(mesh), mesh.vertexCount);

    private static MeshFilter? FindHand(ShrineBossBehavior shrine)
    {
        // ModelLocator.Start can unparent the model before ShrineBossBehavior.Start.
        // Its reference still points to this shrine's hand in either startup order.
        var locator = shrine.GetComponent<ModelLocator>();
        var model = locator ? locator.modelTransform : null;
        if (!model) model = shrine.transform.Find("Base/mdlShrineBoss");
        var filter = model ? model!.GetComponent<MeshFilter>() : null;
        if (filter && Supported(filter!.sharedMesh)) return filter;

        // Allow the mesh to be nested under the model or elsewhere on the shrine.
        if (model)
        {
            foreach (var candidate in model!.GetComponentsInChildren<MeshFilter>(true))
                if (Supported(candidate.sharedMesh)) return candidate;
        }
        foreach (var candidate in shrine.GetComponentsInChildren<MeshFilter>(true))
            if (Supported(candidate.sharedMesh)) return candidate;

        var mesh = filter ? filter!.sharedMesh : null;
        string reason = mesh ? $"{mesh!.name}, vertices={mesh.vertexCount}, readable={mesh.isReadable}"
                             : "missing hand mesh";
        Debug.LogWarning($"[AnimatedMountainShrine] Skipping {shrine.name} {shrine.GetInstanceID()}: {reason}.");
        return null;
    }

    private static void AddPedestal(ShrineBossBehavior __instance)
    {
        try
        {
            if (!__instance || __instance.GetComponent<Clench>()) return;
            var filter = FindHand(__instance);
            if (!filter) return;
            var model = filter!.transform;
            if (model.Find("AnimatedMountainShrine Pedestal")) return;
            var source = model.GetComponent<MeshRenderer>();
            if (!source || !source.sharedMaterial)
            {
                Debug.LogWarning($"[AnimatedMountainShrine] Missing hand renderer or material on {__instance.name}.");
                return;
            }

            if (!pedestal) pedestal = new Pedestal().CreateMesh();
            var weathering = StoneTexture.Properties(source.sharedMaterial);
            var child = new GameObject("AnimatedMountainShrine Pedestal") { layer = model.gameObject.layer };
            child.transform.SetParent(model, false);
            child.AddComponent<MeshFilter>().sharedMesh = pedestal;
            var renderer = child.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = source.sharedMaterial;
            renderer.SetPropertyBlock(weathering);
            Transform? cover = null;
            try { cover = FitCover(model); }
            catch (Exception ex) { Debug.LogWarning($"[AnimatedMountainShrine] Could not fit sand or snow. {ex}"); }
            var clench = __instance.gameObject.AddComponent<Clench>();
            clench.Prepare(__instance, filter, source, renderer, cover);

            // The highest claw would otherwise reach into the floating symbol.
            var symbol = __instance.symbolTransform;
            if (symbol) symbol.localPosition += Vector3.up * Pedestal.HandLift;
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[AnimatedMountainShrine] Could not add the pedestal. {ex}");
        }
    }

    private static Transform? FitCover(Transform model)
    {
        // Both coated variants use this single mesh from the palm to the ground.
        var drift = model.Find("ShrineBossSand");
        if (!drift) return null;
        var filter = drift!.GetComponent<MeshFilter>();
        var source = drift.GetComponent<MeshRenderer>();
        if (!filter || !source || !source.sharedMaterial) return null;
        var mesh = filter.sharedMesh;
        if (!mesh || !mesh.isReadable || AssetName(mesh) != "ShrineBossSand" || mesh.vertexCount != 304)
            return null;

        // Bake the prefab offset into both meshes before separating them.
        var offset = drift.localPosition;
        if (!wristCover) wristCover = ShapeLayer(mesh, offset, Pedestal.FitCoverPoint, "Wrist Cover");
        // Both variants use the same spills. The original renderer supplies the local sand or snow material.
        if (!groundDrift) groundDrift = ShapeLayer(mesh, offset, Pedestal.FitDriftPoint, "Ground Drift", spill: true);

        var cover = new GameObject(wristCover!.name) { layer = drift.gameObject.layer };
        cover.transform.SetParent(model, false);
        cover.AddComponent<MeshFilter>().sharedMesh = wristCover;
        cover.AddComponent<MeshRenderer>().sharedMaterial = source.sharedMaterial;

        filter.sharedMesh = groundDrift;
        drift.localPosition = Vector3.zero;
        drift.gameObject.AddComponent<GroundFit>();
        return cover.transform;
    }

    private static Mesh ShapeLayer(Mesh source, Vector3 offset, Func<Vector3, Vector3> fit, string name, bool spill = false)
    {
        var points = source.vertices;
        for (int i = 0; i < points.Length; i++)
            points[i] = fit(points[i] + offset);
        var layer = Instantiate(source);
        layer.name = "AnimatedMountainShrine " + name;
        layer.vertices = points;
        if (spill) SandSpill.Append(layer);
        layer.RecalculateNormals();
        layer.RecalculateTangents();
        layer.RecalculateBounds();
        return layer;
    }
}

internal sealed class Clench : MonoBehaviour
{
    private ShrineBossBehavior shrine = null!;
    private PurchaseInteraction purchase = null!;
    private NetworkIdentity identity = null!;
    private Renderer hand = null!;
    private Transform? cover;
    private Renderer stone = null!;
    private CrimsonEffect? effect;
    private MeshFilter filter = null!;
    private Mesh original = null!;
    private Mesh animated = null!;
    private HandPose pose = null!;
    private Vector3[] frame = null!;
    private Vector3[] displayed = null!;
    private float elapsed;
    private bool started;
    private bool wasPingable;
    private bool hadSymbol;

    internal void Prepare(ShrineBossBehavior boss, MeshFilter target, Renderer source, Renderer stone, Transform? cover)
    {
        shrine = boss;
        hand = source;
        this.cover = cover;
        this.stone = stone;
        Plugin.Pedestals[hand] = stone;
        filter = target;
        original = filter.sharedMesh;
        frame = original.vertices;
        displayed = new Vector3[frame.Length];
        // Own only our copy, even when another component has already called filter.mesh.
        animated = Instantiate(original);
        filter.sharedMesh = animated;
        animated.MarkDynamic();
        ShowFrame();

        // The prefab's persistent AddShrineStack listener runs before ours.
        purchase = boss.GetComponent<PurchaseInteraction>();
        if (purchase) purchase.onDetailedPurchaseServer.AddListener(OnPurchased);
        identity = boss.GetComponent<NetworkIdentity>();
        wasPingable = identity && identity.isPingable;
        hadSymbol = SymbolVisible;
        Debug.Log($"[AnimatedMountainShrine] Ready {boss.GetInstanceID()} ({original.name}), purchase listener={purchase != null}.");
    }

    private bool SymbolVisible => shrine && shrine.symbolTransform && shrine.symbolTransform.gameObject.activeSelf;

    private void OnPurchased(CostTypeDef.PayCostContext context, CostTypeDef.PayCostResults results)
    {
        // A modded multi-use shrine keeps its symbol until the final purchase.
        if (shrine && (shrine.maxPurchaseCount <= 1 || !SymbolVisible))
            Begin("purchase");
    }

    private void Begin(string trigger)
    {
        if (started) return;
        started = true;
        try
        {
            if (!filter || !animated || filter.sharedMesh != animated)
                throw new InvalidOperationException("The hand mesh was replaced before activation.");
            var triangles = original.triangles;
            pose = new HandPose(frame, triangles);
            try
            {
                effect = new CrimsonEffect(hand, stone, displayed, triangles);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[AnimatedMountainShrine] Playing clench without discharge. {ex}");
            }
            Debug.Log($"[AnimatedMountainShrine] Started clench {shrine.GetInstanceID()} via {trigger}.");
        }
        catch (Exception ex)
        {
            enabled = false;
            Debug.LogError($"[AnimatedMountainShrine] Could not start clench via {trigger}. {ex}");
        }
    }

    private void ShowFrame()
    {
        // Only the hand and its coating move. Collision and the drift stay fixed.
        HandPose.Display(frame, displayed, elapsed, cover);
        animated.vertices = displayed;
        animated.RecalculateBounds();
    }

    private void Update()
    {
        if (!started)
        {
            // Remote clients do not run the server purchase event. Watch for
            // the actual transition, never an already-disabled initial state.
            bool visible = SymbolVisible;
            bool pingable = identity && identity.isPingable;
            if (hadSymbol && !visible) Begin("symbol hidden");
            else if (wasPingable && !pingable) Begin("ping disabled");
            hadSymbol = visible;
            wasPingable = pingable;
            if (!started || !enabled) return;
        }
        if (!animated || !filter || filter.sharedMesh != animated)
        {
            Debug.LogWarning("[AnimatedMountainShrine] Hand mesh changed during clench.");
            enabled = false;
            return;
        }
        elapsed += Time.deltaTime;
        if (frame != null) AnimateHand();
        effect?.Advance(elapsed);
        if (elapsed >= (effect == null ? HandPose.Duration : EffectGeometry.Duration))
            enabled = false;
    }

    private void AnimateHand()
    {
        pose.Apply(frame, Mathf.Clamp01(elapsed / HandPose.Duration));
        ShowFrame();
        animated.RecalculateNormals();
        animated.RecalculateTangents();
        if (elapsed >= HandPose.Duration)
        {
            Debug.Log($"[AnimatedMountainShrine] Finished clench {shrine.GetInstanceID()}.");
            pose = null!;
            frame = null!;
            displayed = null!;
        }
    }

    private void OnDisable()
    {
        effect?.Dispose();
        effect = null;
    }

    private void OnDestroy()
    {
        effect?.Dispose();
        if (purchase) purchase.onDetailedPurchaseServer.RemoveListener(OnPurchased);
        if (hand is not null) Plugin.Pedestals.Remove(hand);
        if (!animated) return;
        if (filter && filter.sharedMesh == animated) filter.sharedMesh = original;
        Destroy(animated);
    }
}
