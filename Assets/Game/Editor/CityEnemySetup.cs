using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

public static class CityEnemySetup
{
    public const string PrefabPath = "Assets/Game/Prefabs/Enemies/Enemy Anil.prefab";
    [MenuItem("Tools/Player/Create Enemy Anil")]
    public static void Build()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Create the scene enemy outside Play Mode.");
        var player = GameObject.FindGameObjectWithTag("Player");
        var source = GameObject.Find("An\u0131l");
        if (source == null || player == null) throw new InvalidOperationException("Scene Player and An\u0131l are required.");
        if (Object.FindAnyObjectByType<CityEnemyShooter>() != null) throw new InvalidOperationException("An enemy already exists; edit that instance instead of duplicating it.");
        EnsureFolder("Assets/Game/Prefabs/Enemies");
        Vector3 spawn = FindSpawn(player.transform, source.transform);
        var enemy = Object.Instantiate(source, spawn, Quaternion.identity);
        enemy.name = "D\u00fc\u015fman An\u0131l"; enemy.tag = "Untagged";
        Undo.RegisterCreatedObjectUndo(enemy, "Create enemy version of An\u0131l");
        var motor = enemy.GetComponent<CityThirdPersonController>(); motor.readPlayerInput = false;
        var animator = enemy.GetComponentInChildren<Animator>(); animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        var follower = enemy.GetComponent<CityAIFollower>();
        if (follower == null) follower = enemy.AddComponent<CityAIFollower>();
        follower.target = player.transform; follower.stoppingDistance = 7.2f; follower.followJumps = false;
        var health = enemy.GetComponent<CityDamageable>(); if (health == null) health = enemy.AddComponent<CityDamageable>();
        health.health = 140f; health.destroyWhenDefeated = false; health.invulnerable = false;
        var combat = enemy.GetComponent<CityPlayerCombat>(); if (combat == null) combat = enemy.AddComponent<CityPlayerCombat>();
        combat.externallyControlled = true; combat.aimCamera = null; combat.damage = 10f; combat.shotsPerSecond = 2f;
        combat.weaponAnimation = AssetDatabase.LoadAssetAtPath<CityWeaponAnimationProfile>(CityWeaponAnimationBuilder.PistolProfilePath);
        var hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
        var pistol = hand.Find("TPS Pistol"); if (pistol == null) pistol = CityTPSSetup.CreatePistol(hand);
        combat.muzzle = pistol.Find("Muzzle");
        if (animator.GetComponent<CityEnemyHitReaction>() == null) animator.gameObject.AddComponent<CityEnemyHitReaction>();
        BuildRagdoll(enemy, animator, health);
        var ai = enemy.AddComponent<CityEnemyShooter>(); ai.target = player.transform;
        var playerHealth = player.GetComponent<CityDamageable>(); if (playerHealth == null) playerHealth = Undo.AddComponent<CityDamageable>(player);
        Undo.RecordObject(playerHealth, "Keep player invulnerable for enemy testing"); playerHealth.invulnerable = true;
        var feedback = player.GetComponent<CityPlayerDamageFeedback>(); if (feedback == null) feedback = Undo.AddComponent<CityPlayerDamageFeedback>(player);
        feedback.view = Camera.main; EditorUtility.SetDirty(feedback); EditorUtility.SetDirty(playerHealth);
        // Store a reusable enemy with no scene-only target references; it finds the player at runtime.
        ai.target = null; follower.target = null;
        PrefabUtility.SaveAsPrefabAssetAndConnect(enemy, PrefabPath, InteractionMode.AutomatedAction);
        ai.target = player.transform; follower.target = player.transform;
        EditorUtility.SetDirty(ai); EditorUtility.SetDirty(follower);
        PrefabUtility.RecordPrefabInstancePropertyModifications(ai); PrefabUtility.RecordPrefabInstancePropertyModifications(follower);
        EditorSceneManager.MarkSceneDirty(enemy.scene); AssetDatabase.SaveAssets();
        Selection.activeGameObject = enemy;
        Debug.Log("[Enemy setup] Enemy An\u0131l, anatomical hitboxes, ragdoll and invulnerable player feedback configured at " + spawn);
    }

    public static void BuildRagdoll(GameObject root, Animator animator, CityDamageable health)
    {
        var bodies = new List<Rigidbody>(); var colliders = new List<Collider>();
        AddBone(animator, health, HumanBodyBones.Hips, HumanBodyBones.Spine, 0.15f, 12f, bodies, colliders);
        AddBone(animator, health, HumanBodyBones.Chest, HumanBodyBones.Neck, 0.17f, 12f, bodies, colliders);
        AddBone(animator, health, HumanBodyBones.Head, HumanBodyBones.LastBone, 0.13f, 5f, bodies, colliders);
        foreach (bool left in new[] { true, false })
        {
            var arm = left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm;
            var elbow = left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm;
            var hand = left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand;
            var thigh = left ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg;
            var knee = left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg;
            var foot = left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot;
            AddBone(animator, health, arm, elbow, 0.065f, 2.5f, bodies, colliders);
            AddBone(animator, health, elbow, hand, 0.055f, 1.5f, bodies, colliders);
            AddBone(animator, health, hand, HumanBodyBones.LastBone, 0.055f, 0.5f, bodies, colliders);
            AddBone(animator, health, thigh, knee, 0.09f, 7f, bodies, colliders);
            AddBone(animator, health, knee, foot, 0.07f, 4f, bodies, colliders);
            AddBone(animator, health, foot, HumanBodyBones.LastBone, 0.075f, 1f, bodies, colliders);
        }
        foreach (var body in bodies)
        {
            Transform parent = body.transform.parent; Rigidbody connected = null;
            while (parent != null && parent != root.transform.parent)
            { connected = parent.GetComponent<Rigidbody>(); if (connected != null) break; parent = parent.parent; }
            if (connected == null) continue;
            var joint = body.gameObject.AddComponent<CharacterJoint>(); joint.connectedBody = connected;
            joint.axis = Vector3.right; joint.swingAxis = Vector3.up;
            joint.lowTwistLimit = new SoftJointLimit { limit = -30f };
            joint.highTwistLimit = new SoftJointLimit { limit = 45f };
            joint.swing1Limit = new SoftJointLimit { limit = 40f };
            joint.swing2Limit = new SoftJointLimit { limit = 30f };
            joint.enableProjection = true; joint.projectionDistance = 0.08f; joint.projectionAngle = 12f;
        }
        var ragdoll = root.GetComponent<CityRagdoll>(); if (ragdoll == null) ragdoll = root.AddComponent<CityRagdoll>();
        ragdoll.bodies = bodies.ToArray(); ragdoll.hitColliders = colliders.ToArray();
    }

    private static void AddBone(Animator animator, CityDamageable health, HumanBodyBones id, HumanBodyBones child,
        float radius, float mass, List<Rigidbody> bodies, List<Collider> colliders)
    {
        Transform bone = animator.GetBoneTransform(id); if (bone == null) return;
        float scale = Mathf.Max(0.001f, Mathf.Abs(bone.lossyScale.x));
        var body = bone.gameObject.AddComponent<Rigidbody>(); body.mass = mass; body.isKinematic = true; body.useGravity = false;
        body.linearDamping = 0.15f; body.angularDamping = 1f; body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        Collider collider;
        var end = child == HumanBodyBones.LastBone ? null : animator.GetBoneTransform(child);
        if (end == null)
        {
            var sphere = bone.gameObject.AddComponent<SphereCollider>(); sphere.radius = radius / scale;
            sphere.center = bone.InverseTransformVector(Vector3.up * (id == HumanBodyBones.Head ? 0.07f : 0f)); collider = sphere;
        }
        else
        {
            Vector3 local = bone.InverseTransformPoint(end.position);
            var capsule = bone.gameObject.AddComponent<CapsuleCollider>(); capsule.radius = radius / scale;
            capsule.center = local * 0.5f;
            Vector3 abs = new Vector3(Mathf.Abs(local.x), Mathf.Abs(local.y), Mathf.Abs(local.z));
            capsule.direction = abs.x > abs.y && abs.x > abs.z ? 0 : abs.y > abs.z ? 1 : 2;
            capsule.height = Mathf.Max(local.magnitude + capsule.radius, capsule.radius * 2f); collider = capsule;
        }
        var hitbox = bone.gameObject.AddComponent<CityHitbox>(); hitbox.owner = health; hitbox.bone = id;
        hitbox.damageMultiplier = id == HumanBodyBones.Head ? 2f : id == HumanBodyBones.Chest || id == HumanBodyBones.Hips ? 1f : 0.75f;
        bodies.Add(body); colliders.Add(collider);
    }

    private static Vector3 FindSpawn(Transform player, Transform friendly)
    {
        Vector3 forward = Camera.main != null ? Vector3.ProjectOnPlane(Camera.main.transform.forward, Vector3.up).normalized : player.forward;
        for (int ring = 0; ring < 2; ring++) for (int i = 0; i < 16; i++)
        {
            Vector3 candidate = player.position + Quaternion.Euler(0f, i * 22.5f, 0f) * forward * (18f - ring * 6f);
            if (!Physics.Raycast(candidate + Vector3.up * 6f, Vector3.down, out var ground, 15f, ~0, QueryTriggerInteraction.Ignore) || ground.normal.y < 0.7f) continue;
            candidate = ground.point + Vector3.up * 0.04f;
            bool blocked = false;
            foreach (var c in Physics.OverlapCapsule(candidate + Vector3.up * 0.4f, candidate + Vector3.up * 1.5f, 0.3f))
                if (!c.transform.IsChildOf(player) && !c.transform.IsChildOf(friendly)) { blocked = true; break; }
            if (blocked) continue;
            Vector3 delta = player.position + Vector3.up * 1.2f - (candidate + Vector3.up * 1.2f);
            foreach (var hit in Physics.RaycastAll(candidate + Vector3.up * 1.2f, delta.normalized, delta.magnitude))
                if (!hit.transform.IsChildOf(player) && !hit.transform.IsChildOf(friendly)) { blocked = true; break; }
            if (!blocked) return candidate;
        }
        throw new InvalidOperationException("No clear nearby enemy spawn was found.");
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        int slash = path.LastIndexOf('/'); EnsureFolder(path.Substring(0, slash));
        AssetDatabase.CreateFolder(path.Substring(0, slash), path.Substring(slash + 1));
    }
}
