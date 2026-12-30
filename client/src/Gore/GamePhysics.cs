using UnityEngine;

namespace Atsuko.Gore
{
    internal sealed class GamePhysics : MonoBehaviour
    {
        public GamePhysics(System.IntPtr p) : base(p) { }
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
