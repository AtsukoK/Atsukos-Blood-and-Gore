using UnityEngine;

namespace Atsuko.Gore
{
    // 1.3.0.9 (user: cut limbs stay stuck in the air, legs left standing; log: the pieces did not move at all): Tarkov runs its physics
    // itself (PhysicsExtensions.Simulation, Physics.simulationMode = Script) and only steps it while a rigidbody it was told about is
    // awake and on screen (UpdateController.SupportRigidbody: ragdolls, grenades, doors...). Our limbs, gibs and head chunks were never
    // told, so once the body's own ragdoll had settled nothing moved them. This tells the game about the rigidbody while it is loose
    // and takes it off again when it rests, goes kinematic or is destroyed.
    internal sealed class GamePhysics : MonoBehaviour
    {
        Rigidbody rb; bool on; float next;
        internal static int Held, Failed;

        internal static void Add(Rigidbody r)
        {
            if (r == null) return;
            var g = r.gameObject.AddComponent<GamePhysics>();
            g.rb = r; g.Set(true);
        }

        void Set(bool want)
        {
            if (want == on) return;
            try
            {
                if (want) PhysicsExtensions.UpdateController.SupportRigidbody(rb, 0f, null);
                else PhysicsExtensions.UpdateController.UnsupportRigidbody(rb);
                on = want; Held += want ? 1 : -1;
            }
            catch (System.Exception e) { if (Failed++ < 3) Plugin.Log.LogWarning("[Gore] game physics: " + e.Message); }
        }

        void Update()
        {
            if (rb == null) { Destroy(this); return; }
            float now = Time.time;
            if (now < next) return;
            next = now + 0.25f;
            bool loose = !rb.isKinematic && !rb.IsSleeping() && rb.gameObject.activeInHierarchy;
            Set(loose);
        }

        void OnDisable() { if (rb != null) Set(false); else if (on) { on = false; Held--; } }
        void OnEnable() { if (rb != null && !rb.isKinematic) Set(true); }
        void OnDestroy() { if (on && rb != null) Set(false); else if (on) { on = false; Held--; } }
    }
}
