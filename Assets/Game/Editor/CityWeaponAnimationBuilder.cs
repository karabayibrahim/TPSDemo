using System;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class CityWeaponAnimationBuilder
{
    public const string Folder = "Assets/Game/Animations/Player/Weapons";
    public const string PistolProfilePath = Folder + "/Pistol.asset";
    private const string Pack = "Assets/Game/Animations/Pistol_Handgun Locomotion Pack/";

    [MenuItem("Tools/Player/Configure Weapon Locomotion")]
    public static void Build()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Configure weapons outside Play Mode.");
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Game/Animations/Player", "Weapons");
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>("Assets/Game/Animations/Player/CityPlayer.controller");
        if (controller == null) throw new InvalidOperationException("CityPlayer controller is missing.");
        var idle = InPlace("pistol idle", "Weapon Aim Idle");
        var walk = InPlace("pistol walk", "Weapon Walk Forward");
        var back = InPlace("pistol walk backward", "Weapon Walk Backward");
        var left = InPlace("pistol strafe", "Weapon Strafe Left");
        var right = InPlace("pistol strafe (2)", "Weapon Strafe Right");
        var run = InPlace("pistol run", "Weapon Run Forward");
        var runBack = InPlace("pistol run backward", "Weapon Run Backward");
        Parameter(controller, "WeaponAiming", AnimatorControllerParameterType.Bool);
        Parameter(controller, "WeaponMoveX", AnimatorControllerParameterType.Float);
        Parameter(controller, "WeaponMoveY", AnimatorControllerParameterType.Float);
        var machine = controller.layers[0].stateMachine;
        var normal = Find(machine, "Idle Walk Run Blend");
        var aim = Find(machine, "Weapon Aim Locomotion");
        if (aim == null) aim = machine.AddState("Weapon Aim Locomotion", new Vector3(350f, 350f));
        var tree = aim.motion as BlendTree;
        if (tree == null) { tree = new BlendTree { name = "Weapon Directional Locomotion" }; AssetDatabase.AddObjectToAsset(tree, controller); }
        tree.blendType = BlendTreeType.FreeformDirectional2D;
        tree.blendParameter = "WeaponMoveX"; tree.blendParameterY = "WeaponMoveY";
        tree.useAutomaticThresholds = false;
        tree.children = new[] {
            Child(idle, Vector2.zero, 1f),
            Child(walk, Vector2.up, Pace("pistol walk", 1.8f)),
            Child(back, Vector2.down, Pace("pistol walk backward", 1.8f)),
            Child(left, Vector2.left, Pace("pistol strafe", 1.8f)),
            Child(right, Vector2.right, Pace("pistol strafe (2)", 1.8f)),
            Child(run, Vector2.up * 2f, Pace("pistol run", 5f)),
            Child(runBack, Vector2.down * 2f, Pace("pistol run backward", 5f)),
            Child(left, Vector2.left * 2f, Pace("pistol strafe", 5f)),
            Child(right, Vector2.right * 2f, Pace("pistol strafe (2)", 5f))
        };
        aim.motion = tree; aim.speed = 1f; aim.speedParameterActive = false;
        aim.iKOnFeet = false; aim.writeDefaultValues = true;
        // Only regular ground locomotion can enter aim. Dodge states retain their authored transitions.
        foreach (var transition in normal.transitions)
            if (transition.destinationState == aim) normal.RemoveTransition(transition);
        var enter = normal.AddTransition(aim); enter.hasExitTime = false; enter.duration = 0.16f;
        enter.AddCondition(AnimatorConditionMode.If, 0f, "WeaponAiming");
        enter.AddCondition(AnimatorConditionMode.If, 0f, "Grounded");
        foreach (var t in aim.transitions) aim.RemoveTransition(t);
        Transition(aim, normal, "WeaponAiming", AnimatorConditionMode.IfNot);
        Transition(aim, Find(machine, "JumpStart"), "Jump", AnimatorConditionMode.If);
        Transition(aim, Find(machine, "InAir"), "FreeFall", AnimatorConditionMode.If);
        EditorUtility.SetDirty(tree); EditorUtility.SetDirty(aim); EditorUtility.SetDirty(normal); EditorUtility.SetDirty(controller);
        string overridePath = Folder + "/Pistol.overrideController";
        var overrides = AssetDatabase.LoadAssetAtPath<AnimatorOverrideController>(overridePath);
        if (overrides == null) { overrides = new AnimatorOverrideController(controller); AssetDatabase.CreateAsset(overrides, overridePath); }
        overrides.runtimeAnimatorController = controller;
        var profile = AssetDatabase.LoadAssetAtPath<CityWeaponAnimationProfile>(PistolProfilePath);
        if (profile == null) { profile = ScriptableObject.CreateInstance<CityWeaponAnimationProfile>(); AssetDatabase.CreateAsset(profile, PistolProfilePath); }
        profile.weaponType = CityWeaponType.Pistol; profile.animationController = overrides;
        EditorUtility.SetDirty(overrides); EditorUtility.SetDirty(profile);
        foreach (var combat in UnityEngine.Object.FindObjectsByType<CityPlayerCombat>())
        {
            if (combat.weaponAnimation != null && combat.weaponAnimation != profile) continue;
            Undo.RecordObject(combat, "Assign pistol animation profile");
            combat.weaponAnimation = profile; EditorUtility.SetDirty(combat);
            EditorSceneManager.MarkSceneDirty(combat.gameObject.scene);
        }
        AssetDatabase.SaveAssets();
        Debug.Log("[Weapon animations] Pistol profile and directional aim locomotion configured.");
    }

    private static ChildMotion Child(AnimationClip clip, Vector2 position, float speed)
        => new ChildMotion { motion = clip, position = position, timeScale = speed };

    private static float Pace(string name, float speed)
        => Mathf.Clamp(speed / Mathf.Max(0.5f, Load(name).averageSpeed.magnitude), 0.5f, 2.5f);

    private static AnimationClip Load(string name)
    {
        foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(Pack + name + ".fbx"))
            if (asset is AnimationClip clip && !clip.name.StartsWith("__preview")) return clip;
        throw new InvalidOperationException("Missing pistol clip: " + name);
    }

    private static AnimationClip InPlace(string sourceName, string name)
    {
        var source = Load(sourceName);
        if (!source.isHumanMotion) throw new InvalidOperationException(sourceName + " must be humanoid.");
        string path = Folder + "/" + name + ".anim";
        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
        if (clip == null) { clip = new AnimationClip(); AssetDatabase.CreateAsset(clip, path); }
        EditorUtility.CopySerialized(source, clip); clip.name = name;
        AnimationUtility.SetAnimationEvents(clip, Array.Empty<AnimationEvent>());
        foreach (var binding in AnimationUtility.GetCurveBindings(clip))
            if (binding.propertyName == "RootT.x" || binding.propertyName == "RootT.z")
                AnimationUtility.SetEditorCurve(clip, binding, AnimationCurve.Constant(0f, source.length, 0f));
        var settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = true; settings.loopBlend = true;
        settings.keepOriginalOrientation = true; settings.keepOriginalPositionXZ = true;
        settings.loopBlendOrientation = true; settings.loopBlendPositionXZ = true;
        AnimationUtility.SetAnimationClipSettings(clip, settings);
        EditorUtility.SetDirty(clip); return clip;
    }

    private static AnimatorState Find(AnimatorStateMachine machine, string name)
    {
        foreach (var child in machine.states) if (child.state.name == name) return child.state;
        return null;
    }

    private static void Parameter(AnimatorController controller, string name, AnimatorControllerParameterType type)
    {
        foreach (var p in controller.parameters) if (p.name == name) return;
        controller.AddParameter(name, type);
    }

    private static void Transition(AnimatorState from, AnimatorState to, string parameter, AnimatorConditionMode mode)
    {
        if (to == null) throw new InvalidOperationException("Required locomotion state missing.");
        var t = from.AddTransition(to); t.hasExitTime = false; t.duration = 0.12f;
        t.AddCondition(mode, 0f, parameter);
    }
}
