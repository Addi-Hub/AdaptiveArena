using UnityEngine;

[DefaultExecutionOrder(10000)]
public sealed class ArenaLearningInterfacePhysics : MonoBehaviour
{
    public ArenaLearningInterfaceChecks owner;
    private void FixedUpdate() { if (owner != null) owner.Simulate(); }
}
