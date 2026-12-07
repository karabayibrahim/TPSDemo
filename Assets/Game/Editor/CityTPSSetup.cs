using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class CityTPSSetup
{
    [MenuItem("Tools/Player/Configure TPS Combat")]
    public static void Configure()
    {
        if (Application.isPlaying) throw new System.InvalidOperationException("Configure TPS outside Play Mode.");
        foreach (var motor in Object.FindObjectsByType<CityThirdPersonController>())
        {
            Animator animator = motor.GetComponentInChildren<Animator>();
            if (animator == null || !animator.isHuman) continue;
            Undo.RecordObject(motor, "Configure TPS movement");
            motor.runSpeed = 5f; motor.walkSpeed = 1.8f;
            CharacterController capsule = motor.GetComponent<CharacterController>();
            Undo.RecordObject(capsule, "Configure ground clearance");
            capsule.skinWidth = 0.015f; capsule.stepOffset = 0.32f;
            var pose = animator.GetComponent<CityHumanoidPose>();
            if (pose == null) pose = Undo.AddComponent<CityHumanoidPose>(animator.gameObject);
            var ik = animator.GetComponent<HumanoidSlopeFootIK>();
            if (ik == null) ik = Undo.AddComponent<HumanoidSlopeFootIK>(animator.gameObject);
            Undo.RecordObject(ik, "Tune foot placement");
            ik.footResponse = 24f; ik.maximumPelvisDrop = 0.18f;
            // Ground both player and companion without changing their horizontal placement.
            Undo.RecordObject(motor.transform, "Settle character on visible ground");
            capsule.enabled = false;
            float highest = float.NegativeInfinity;
            foreach (var hit in Physics.RaycastAll(motor.transform.position + Vector3.up, Vector3.down, 2f, motor.groundLayers, QueryTriggerInteraction.Ignore))
                if (!hit.transform.IsChildOf(motor.transform) && hit.normal.y > 0.65f) highest = Mathf.Max(highest, hit.point.y);
            if (!float.IsNegativeInfinity(highest)) motor.transform.position = new Vector3(motor.transform.position.x, highest + 0.018f, motor.transform.position.z);
            capsule.enabled = true;
            if (motor.readPlayerInput)
            {
                var combat = motor.GetComponent<CityPlayerCombat>();
                if (combat == null) combat = Undo.AddComponent<CityPlayerCombat>(motor.gameObject);
                Undo.RecordObject(combat, "Configure pistol"); combat.aimCamera = Camera.main;
                Transform hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
                Transform gun = hand.Find("TPS Pistol");
                if (gun == null) gun = CreatePistol(hand);
                combat.muzzle = gun.Find("Muzzle");
                EditorUtility.SetDirty(combat);
            }
            EditorUtility.SetDirty(motor); EditorUtility.SetDirty(capsule); EditorUtility.SetDirty(ik);
            EditorSceneManager.MarkSceneDirty(motor.gameObject.scene);
        }
        var camera = Camera.main != null ? Camera.main.GetComponent<CityThirdPersonCamera>() : null;
        if (camera != null)
        {
            Undo.RecordObject(camera, "Configure shoulder camera");
            camera.shoulderOffset = 0.45f; camera.aimDistance = 2.5f;
            camera.ResetView(); EditorUtility.SetDirty(camera);
        }
        AssetDatabase.SaveAssets();
    }

    public static Transform CreatePistol(Transform hand)
    {
        var root = new GameObject("TPS Pistol"); Undo.RegisterCreatedObjectUndo(root, "Create TPS pistol");
        root.transform.SetParent(hand, false);
        Quaternion grip = Quaternion.Euler(0f, -90f, -8f);
        root.transform.localRotation = Quaternion.Inverse(grip);
        root.transform.localPosition = Quaternion.Inverse(grip) * new Vector3(0f, 0.025f, 0.08f);
        const string path = "Assets/Game/Animations/Player/PistolMetal.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            material.SetColor("_BaseColor", new Color(0.07f, 0.08f, 0.09f));
            material.SetFloat("_Metallic", 0.7f); material.SetFloat("_Smoothness", 0.55f);
            AssetDatabase.CreateAsset(material, path);
        }
        Part(root.transform, "Slide", new Vector3(0f, 0.045f, 0.065f), new Vector3(0.038f, 0.045f, 0.22f), material);
        Part(root.transform, "Grip", new Vector3(0f, -0.035f, -0.005f), new Vector3(0.034f, 0.105f, 0.055f), material);
        Part(root.transform, "Trigger guard", new Vector3(0f, -0.025f, 0.052f), new Vector3(0.024f, 0.012f, 0.065f), material);
        var muzzle = new GameObject("Muzzle"); muzzle.transform.SetParent(root.transform, false);
        muzzle.transform.localPosition = new Vector3(0f, 0.045f, 0.18f);
        return root.transform;
    }

    private static void Part(Transform parent, string name, Vector3 position, Vector3 scale, Material material)
    {
        var part = GameObject.CreatePrimitive(PrimitiveType.Cube); part.name = name;
        Object.DestroyImmediate(part.GetComponent<Collider>());
        part.transform.SetParent(parent, false); part.transform.localPosition = position; part.transform.localScale = scale;
        part.GetComponent<Renderer>().sharedMaterial = material;
    }
}
