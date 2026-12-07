using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public static class CityEnemyValidation
{
    public static string LastResult { get; private set; }
    private const float Dt = 1f / 60f;
    private static int checks, failures;
    [MenuItem("Tools/Player/Validate Enemy In Play Mode")]
    public static void Run()
    {
        if (!Application.isPlaying) throw new System.InvalidOperationException("Enter Play Mode first.");
        checks = failures = 0;
        var random = Random.state; Random.InitState(307);
        var fixture = new GameObject("Temporary enemy validation");
        SimulationMode simulation = Physics.simulationMode;
        try
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube); floor.transform.SetParent(fixture.transform);
            floor.transform.position = new Vector3(5000f, 99.8f, 5000f); floor.transform.localScale = new Vector3(100f, 0.4f, 100f);
            var player = Object.Instantiate(GameObject.FindGameObjectWithTag("Player"), new Vector3(5000f, 100.04f, 5000f), Quaternion.identity, fixture.transform);
            player.tag = "Untagged";
            var playerMotor = player.GetComponent<CityThirdPersonController>(); playerMotor.enabled = false;
            playerMotor.animator.Rebind(); playerMotor.animator.Update(0f);
            var playerCombat = player.GetComponent<CityPlayerCombat>(); playerCombat.enabled = false;
            var playerHealth = player.GetComponent<CityDamageable>(); var feedback = player.GetComponent<CityPlayerDamageFeedback>();
            float initialHealth = playerHealth.health;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CityEnemySetup.PrefabPath);
            var enemy = Object.Instantiate(prefab, new Vector3(5000f, 100.04f, 5018f), Quaternion.identity, fixture.transform);
            var ai = enemy.GetComponent<CityEnemyShooter>(); ai.target = player.transform; ai.enabled = false;
            var motor = enemy.GetComponent<CityThirdPersonController>(); motor.enabled = false;
            var follower = enemy.GetComponent<CityAIFollower>(); follower.enabled = false;
            var combat = enemy.GetComponent<CityPlayerCombat>();
            var health = enemy.GetComponent<CityDamageable>(); var ragdoll = enemy.GetComponent<CityRagdoll>();
            var reaction = enemy.GetComponentInChildren<CityEnemyHitReaction>();
            motor.animator.Rebind(); motor.animator.Update(0f); Physics.SyncTransforms();
            ai.Tick(Dt);
            Check(!ai.IsEngaging && ai.ShotsFired == 0 && follower.enabled, "Far enemy approaches before shooting");
            for (int i = 0; i < 300; i++) Tick(ai, motor, combat, follower, reaction);
            Check(ai.IsEngaging && ai.ShotsFired > 0 && Vector3.Distance(enemy.transform.position, player.transform.position) < 11f,
                "Enemy closes distance, stops and opens fire");
            Check(playerHealth.health == initialHealth && !playerHealth.IsDefeated, "Enemy shots cannot kill the player");
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube); wall.transform.SetParent(fixture.transform);
            wall.transform.position = (player.transform.position + enemy.transform.position) * 0.5f + Vector3.up * 1.4f;
            wall.transform.localScale = new Vector3(8f, 3f, 0.3f); Physics.SyncTransforms();
            int shots = ai.ShotsFired;
            ai.Tick(1f);
            Check(!ai.IsEngaging && ai.ShotsFired == shots && !ai.HasLineOfSight(player.transform.position + Vector3.up), "Wall blocks enemy fire and line of sight");
            wall.SetActive(false); Physics.SyncTransforms();
            ai.firstShotDelay = 0f; ai.shotInterval = 0.1f; combat.shotsPerSecond = 30f;
            ai.accuracy = 0f; int hits = feedback.HitCount; shots = ai.ShotsFired;
            for (int i = 0; i < 180; i++) Tick(ai, motor, combat, follower, reaction);
            Check(ai.ShotsFired > shots + 5 && feedback.HitCount == hits, "Zero accuracy produces actual misses");
            ai.accuracy = 1f; hits = feedback.HitCount;
            for (int i = 0; i < 120; i++) Tick(ai, motor, combat, follower, reaction);
            Check(feedback.HitCount > hits + 3 && feedback.Visibility > 0f && playerHealth.health == initialHealth,
                "Actual hits show blood/direction feedback while player remains invulnerable");
            ai.accuracy = 0.38f; hits = feedback.HitCount; shots = ai.ShotsFired;
            for (int i = 0; i < 600; i++) Tick(ai, motor, combat, follower, reaction);
            int fired = ai.ShotsFired - shots, landed = feedback.HitCount - hits;
            Check(fired > 30 && landed > fired * 0.15f && landed < fired * 0.65f,
                $"Probabilistic fire hits and misses: {landed}/{fired}");
            var boxes = enemy.GetComponentsInChildren<CityHitbox>();
            Check(boxes.Length >= 13, "Enemy has separate anatomical hitboxes");
            foreach (var bone in new[] { HumanBodyBones.Head, HumanBodyBones.Chest, HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerLeg })
            {
                CityHitbox box = null; foreach (var b in boxes) if (b.bone == bone) box = b;
                float before = health.health;
                box.Receive(1f, box.transform.position, Vector3.forward, player.transform.position);
                reaction.Tick(0.08f); motor.animator.Update(Dt);
                Check(health.health < before && reaction.IsStunned && reaction.LastHitBone == bone,
                    "Region-specific damage and recoil: " + bone);
            }
            Physics.simulationMode = SimulationMode.Script;
            Vector3 supportedRoot = enemy.transform.position;
            for (int i = 0; i < 12; i++)
            {
                reaction.SendMessage("FixedUpdate");
                Physics.Simulate(Dt);
            }
            Check(reaction.PhysicalDeflection > 1f && reaction.PhysicalDeflection <= 38.1f &&
                Vector3.Distance(supportedRoot, enemy.transform.position) < 0.01f && motor.animator.enabled,
                "Live hit drives bounded physics recoil while root stays supported and animator continues");
            Physics.simulationMode = simulation;
            shots = ai.ShotsFired;
            for (int i = 0; i < 25; i++) Tick(ai, motor, combat, follower, reaction);
            Check(ai.ShotsFired == shots && combat.IsAiming && reaction.IsPhysicalReactionActive,
                "Supported hit recoil preserves aim animation and interrupts fire");
            for (int i = 0; i < 90; i++) Tick(ai, motor, combat, follower, reaction);
            Check(ai.ShotsFired > shots, "Enemy resumes shooting after temporary stun");
            // Exercise the player's complete bullet trace: navigation capsule must not swallow headshots.
            CityHitbox head = null; foreach (var b in boxes) if (b.bone == HumanBodyBones.Head) head = b;
            playerCombat.enabled = true; playerCombat.damage = 5f;
            playerCombat.SetExternalAim(true, head.GetComponent<Collider>().bounds.center + Vector3.up * 0.08f);
            playerCombat.Simulate(true, false, 1f);
            float beforeShot = health.health;
            bool shot = playerCombat.TryFire();
            Check(shot && health.health < beforeShot && reaction.LastHitBone == HumanBodyBones.Head,
                "Player bullet trace reaches head hitbox through motor capsule: " + (playerCombat.LastHit != null ? playerCombat.LastHit.name : "none") + ", region=" + reaction.LastHitBone);
            foreach (var body in ragdoll.bodies) Check(body.isKinematic, "Live ragdoll body follows animation");
            Vector3 hipBefore = ragdoll.bodies[0].position;
            head.Receive(1000f, head.transform.position, Vector3.forward, player.transform.position);
            Check(health.IsDefeated && ragdoll.IsActive && !motor.animator.enabled && !motor.Capsule.enabled && !combat.enabled,
                "Death disables animation, movement and shooting and activates ragdoll");
            foreach (var body in ragdoll.bodies) Check(!body.isKinematic && body.useGravity, "Dead ragdoll body is dynamic");
            Physics.simulationMode = SimulationMode.Script;
            for (int i = 0; i < 120; i++) { Physics.SyncTransforms(); Physics.Simulate(Dt); }
            Vector3 hipAfter = ragdoll.bodies[0].position;
            Check(!float.IsNaN(hipAfter.y) && hipAfter.y < hipBefore.y - 0.2f && hipAfter.y > 99.9f,
                "Ragdoll falls and remains supported by the ground: " + hipAfter);
        }
        catch (System.Exception e) { failures++; Debug.LogException(e); }
        finally
        {
            Physics.simulationMode = simulation; Random.state = random; Object.DestroyImmediate(fixture);
            SessionState.SetInt("CityEnemyValidation.Failures", failures);
            Debug.Log($"[Enemy validation] {checks - failures}/{checks} passed; failures={failures}");
        }
    }

    private static void Tick(CityEnemyShooter ai, CityThirdPersonController motor, CityPlayerCombat combat,
        CityAIFollower follower, CityEnemyHitReaction reaction)
    {
        reaction.Tick(Dt); ai.Tick(Dt);
        Vector3 desired = Vector3.zero;
        if (follower.enabled) { follower.Tick(Dt); desired = follower.DesiredDirection; }
        motor.Simulate(new Vector2(desired.x, desired.z), follower.enabled && follower.WantsSprint, false, Dt);
        combat.Simulate(ai.IsEngaging, false, Dt);
        motor.animator.Update(Dt); Physics.SyncTransforms();
    }
    private static void Check(bool condition, string message)
    {
        checks++; if (!condition) failures++;
        LastResult = checks + " checks, " + failures + " failures";
        Debug.Log("[Enemy validation] " + (condition ? "PASS " : "FAIL ") + message);
    }
}
