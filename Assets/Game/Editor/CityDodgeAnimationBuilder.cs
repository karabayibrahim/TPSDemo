using System;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Object = UnityEngine.Object;

public static class CityDodgeAnimationBuilder
{
    public const string Folder = "Assets/Game/Animations/Player/Dodge";
    private const string SourcePath = "Assets/Game/Animations/Jump Away.fbx";

    [MenuItem("Tools/Player/Build Animated Shoot Dodge")]
    public static void Build()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Build dodge animations outside Play Mode.");
        AnimationClip source = LoadClip(SourcePath);
        if (source == null || !source.isHumanMotion) throw new InvalidOperationException("Jump Away requires a humanoid animation clip.");
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Game/Animations/Player", "Dodge");
        var anticipation = Extract(source, "Dodge Anticipation", 0.5f, 0.98f, false);
        var flight = Extract(source, "Dodge Flight", 0.98f, 1.46f, false);
        var landing = Extract(source, "Dodge Landing", 1.46f, 2.08f, false);
        var prone = Extract(source, "Dodge Prone", 2.35f, 2.35f, true);
        var left = Recovery("Assets/Game/Animations/Standing Up_Left.fbx", "Left");
        var right = Recovery("Assets/Game/Animations/Standing Up_Right.fbx", "Right");
        var forward = Recovery("Assets/Game/Animations/Stand Up_ForwARD.fbx", "Forward");
        var backward = Recovery("Assets/Game/Animations/Stand Up_Bacward.fbx", "Backward", 1.55f, 6.15f);
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>("Assets/Game/Animations/Player/CityPlayer.controller");
        if (controller == null) throw new InvalidOperationException("CityPlayer animator controller is missing.");
        Undo.RecordObject(controller, "Configure authored dodge animation states");
        foreach (string parameter in new[] { "AnticipationPhase", "FlightPhase", "LandingPhase", "PronePhase", "RecoveryPhase" })
            if (Array.FindIndex(controller.parameters, p => p.name == parameter) < 0)
                controller.AddParameter(parameter, AnimatorControllerParameterType.Float);
        AnimatorControllerLayer[] layers = controller.layers;
        layers[0].iKPass = true;
        var machine = layers[0].stateMachine;
        foreach (var clip in new[] { anticipation, flight, landing, prone, left, right, forward, backward })
        {
            AnimatorState state = null;
            foreach (var child in machine.states) if (child.state.name == clip.name) state = child.state;
            if (state == null) state = machine.AddState(clip.name, new Vector3(650f, 70f + machine.states.Length * 60f));
            state.motion = clip; state.speed = 0f; state.timeParameterActive = true;
            state.timeParameter = clip.name == "Dodge Anticipation" ? "AnticipationPhase" :
                clip.name == "Dodge Flight" ? "FlightPhase" : clip.name == "Dodge Landing" ? "LandingPhase" :
                clip.name == "Dodge Prone" ? "PronePhase" : "RecoveryPhase"; state.iKOnFeet = false; state.writeDefaultValues = true;
            EditorUtility.SetDirty(state);
        }
        controller.layers = layers; EditorUtility.SetDirty(controller);
        foreach (var motor in Object.FindObjectsByType<CityThirdPersonController>())
        {
            Undo.RecordObject(motor, "Tune animated shoot dodge");
            motor.anticipationDuration = 0.16f; motor.landingDuration = 0.3f;
            motor.getUpLeft = left; motor.getUpRight = right; motor.getUpForward = forward; motor.getUpBackward = backward;
            motor.recoveryDuration = forward.length; motor.proneDuration = 1.25f;
            motor.diveLift = 5.1f; motor.diveSpeed = 7.2f;
            EditorUtility.SetDirty(motor);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(motor.gameObject.scene);
        }
        AssetDatabase.SaveAssets();
        Debug.Log("[Dodge animation] Directional recoveries and independent phase sampling assigned.");
    }

    private static AnimationClip Recovery(string path, string direction, float start = 0f, float end = -1f)
    {
        var source = LoadClip(path);
        if (source == null || !source.isHumanMotion) throw new InvalidOperationException(path + " requires a humanoid clip.");
        end = end < 0f ? source.length : Mathf.Min(end, source.length);
        var clip = Extract(source, "Dodge Get Up " + direction, start, end, false);
        // All four authored clips should finish in the player's forward frame.
        var bindings = AnimationUtility.GetCurveBindings(clip);
        var q = Quaternion.identity;
        foreach (var binding in bindings)
        {
            float value = AnimationUtility.GetEditorCurve(clip, binding).Evaluate(clip.length);
            switch (binding.propertyName) { case "RootQ.x": q.x = value; break; case "RootQ.y": q.y = value; break;
                case "RootQ.z": q.z = value; break; case "RootQ.w": q.w = value; break; }
        }
        Quaternion heading = Quaternion.Euler(0f, -q.eulerAngles.y, 0f);
        AnimationCurve[] rotations = new AnimationCurve[4];
        for (int i = 0; i < 4; i++) rotations[i] = AnimationUtility.GetEditorCurve(clip, EditorCurveBinding.FloatCurve("", typeof(Animator), "RootQ." + "xyzw"[i]));
        if (Array.TrueForAll(rotations, curve => curve != null))
        {
            var corrected = new[] { new AnimationCurve(), new AnimationCurve(), new AnimationCurve(), new AnimationCurve() };
            int samples = Mathf.CeilToInt(clip.length * 60f);
            for (int i = 0; i <= samples; i++)
            {
                float t = clip.length * i / samples;
                Quaternion rotation = heading * new Quaternion(rotations[0].Evaluate(t), rotations[1].Evaluate(t), rotations[2].Evaluate(t), rotations[3].Evaluate(t));
                for (int axis = 0; axis < 4; axis++) corrected[axis].AddKey(t, rotation[axis]);
            }
            for (int i = 0; i < 4; i++) { LinearTangents(corrected[i]); AnimationUtility.SetEditorCurve(clip,
                EditorCurveBinding.FloatCurve("", typeof(Animator), "RootQ." + "xyzw"[i]), corrected[i]); }
        }
        // Finish in the exact standing pose used by locomotion, without a second settling twitch.
        var idle = LoadClip("Assets/Starter Assets/Runtime/ThirdPersonController/Character/Animations/Stand--Idle.anim.fbx");
        if (idle != null)
        {
            float settleStart = Mathf.Max(0f, clip.length - 0.22f);
            foreach (var binding in AnimationUtility.GetCurveBindings(clip))
            {
                var target = AnimationUtility.GetEditorCurve(idle, binding);
                if (target == null) continue;
                var original = AnimationUtility.GetEditorCurve(clip, binding);
                var curve = new AnimationCurve();
                int samples = Mathf.CeilToInt(clip.length * 60f);
                for (int i = 0; i <= samples; i++)
                {
                    float t = clip.length * i / samples;
                    float weight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(settleStart, clip.length, t));
                    float value = binding.propertyName == "RootT.x" || binding.propertyName == "RootT.z" ? 0f :
                        Mathf.Lerp(original.Evaluate(t), target.Evaluate(0f), weight);
                    curve.AddKey(t, value);
                }
                LinearTangents(curve); AnimationUtility.SetEditorCurve(clip, binding, curve);
            }
        }
        clip.EnsureQuaternionContinuity(); EditorUtility.SetDirty(clip); return clip;
    }

    private static AnimationClip LoadClip(string path)
    {
        foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(path))
            if (asset is AnimationClip clip && !clip.name.StartsWith("__preview")) return clip;
        return null;
    }

    private static AnimationClip NewClip(string name)
    {
        string path = Folder + "/" + name + ".anim";
        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
        if (clip == null) { clip = new AnimationClip(); AssetDatabase.CreateAsset(clip, path); }
        clip.ClearCurves(); clip.name = name; clip.frameRate = 60f;
        AnimationUtility.SetAnimationEvents(clip, Array.Empty<AnimationEvent>());
        return clip;
    }

    private static AnimationClip Extract(AnimationClip source, string name, float start, float end, bool hold)
    {
        var clip = NewClip(name);
        float duration = hold ? 0.5f : end - start;
        foreach (var binding in AnimationUtility.GetCurveBindings(source))
        {
            var original = AnimationUtility.GetEditorCurve(source, binding);
            var curve = new AnimationCurve();
            int count = Mathf.CeilToInt(duration * 60f);
            for (int i = 0; i <= count; i++)
            {
                float time = duration * i / count;
                // The capsule supplies world travel. Keep source body articulation and vertical compression.
                float value = binding.propertyName == "RootT.x" || binding.propertyName == "RootT.z" ? 0f : original.Evaluate(start + (hold ? 0f : time));
                if (binding.propertyName.StartsWith("RightHand.") && binding.propertyName.Contains("Stretched"))
                    value = binding.propertyName.Contains("Thumb") ? -0.05f : binding.propertyName.Contains("Index") ? -0.25f : -0.55f;
                curve.AddKey(time, value);
            }
            LinearTangents(curve);
            AnimationUtility.SetEditorCurve(clip, binding, curve);
        }
        clip.EnsureQuaternionContinuity();
        var settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = hold; settings.keepOriginalOrientation = true;
        settings.keepOriginalPositionXZ = true; settings.keepOriginalPositionY = true;
        settings.heightFromFeet = false;
        settings.loopBlendOrientation = true; settings.loopBlendPositionXZ = true; settings.loopBlendPositionY = true;
        AnimationUtility.SetAnimationClipSettings(clip, settings);
        EditorUtility.SetDirty(clip); return clip;
    }

    private static void LinearTangents(AnimationCurve curve)
    {
        for (int i = 0; i < curve.length; i++)
        {
            AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.Linear);
            AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.Linear);
        }
    }
}
