#if UNITY_EDITOR
using System;
using System.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class ArenaParallelPhysicsChecks : MonoBehaviour
{
    [MenuItem("Adaptive Arena/Checks/Parallel physics (Play Mode)")]
    private static void Run()
    {
        if (!Application.isPlaying || ArenaSelfPlaySession.Busy || ArenaEvaluationSession.Busy)
        {
            Debug.LogWarning("Enter Play Mode in MainMenu with no training running, then run the parallel physics check.");
            return;
        }
        var owner = new GameObject("Parallel physics checks");
        var check = owner.AddComponent<ArenaParallelPhysicsChecks>();
        check.StartCoroutine(check.Verify());
    }

    private IEnumerator Verify()
    {
        Scene a = default, b = default;
        Exception failure = null;
        try
        {
            string suffix = Guid.NewGuid().ToString("N");
            a = SceneManager.CreateScene("ArenaCheck-A-" + suffix, new CreateSceneParameters(LocalPhysicsMode.Physics2D));
            b = SceneManager.CreateScene("ArenaCheck-B-" + suffix, new CreateSceneParameters(LocalPhysicsMode.Physics2D));
            var pa = a.GetPhysicsScene2D(); var pb = b.GetPhysicsScene2D();
            if (!pa.IsValid() || !pb.IsValid() || pa == pb || pa == Physics2D.defaultPhysicsScene)
                throw new Exception("Physics scenes are not isolated.");
            var first = Body(a, Vector2.zero);
            var second = Body(b, new Vector2(4, 0));
            // This obstacle overlaps the path in world coordinates, but belongs to B only.
            var obstacle = new GameObject("Other-scene obstacle", typeof(BoxCollider2D));
            SceneManager.MoveGameObjectToScene(obstacle, b);
            obstacle.transform.position = Vector3.right;
            Physics2D.SyncTransforms();
            first.linearVelocity = second.linearVelocity = new Vector2(10, 0);
            if (!pa.Simulate(.1f)) throw new Exception("Could not advance scene A.");
            if (Mathf.Abs(first.position.x - 1f) > .05f || Mathf.Abs(second.position.x - 4f) > .001f)
                throw new Exception("Scene A interacted with scene B or advanced its body.");
            if (!pb.Simulate(.1f)) throw new Exception("Could not advance scene B.");
            if (Mathf.Abs(second.position.x - 5f) > .05f || Mathf.Abs(first.position.x - 1f) > .05f)
                throw new Exception("Scene B changed scene A's physics state.");
        }
        catch (Exception error) { failure = error; }
        if (a.IsValid() && a.isLoaded) yield return SceneManager.UnloadSceneAsync(a);
        if (b.IsValid() && b.isLoaded) yield return SceneManager.UnloadSceneAsync(b);
        if (failure == null) Debug.Log("PARALLEL PHYSICS CHECK PASSED: independent stepping and cross-scene collision isolation.");
        else Debug.LogException(failure);
        Destroy(gameObject);
    }

    private static Rigidbody2D Body(Scene scene, Vector2 position)
    {
        var owner = new GameObject("Check body", typeof(Rigidbody2D), typeof(CircleCollider2D));
        SceneManager.MoveGameObjectToScene(owner, scene);
        owner.GetComponent<CircleCollider2D>().radius = .2f;
        var body = owner.GetComponent<Rigidbody2D>();
        body.gravityScale = 0; body.position = position;
        return body;
    }
}
#endif
