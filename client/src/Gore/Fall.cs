using UnityEngine;

namespace Atsuko.Gore
{
    internal sealed class Fall : MonoBehaviour
    {
        public Fall(System.IntPtr p) : base(p) { }
        public Vector3 Velocity, Spin;
        public Vector3 Middle;
        public Vector3 Along = Vector3.up;
        public float Rest = 0.05f;
        static int mask = -2;

        internal static bool Lost(float y) => y < (Atsuko.BloodFlow.TestRoom.Built ? Atsuko.BloodFlow.TestRoom.O.y - 200f : -1000f);

        static int Mask()
        {
            if (mask == -2)
            {
                int bodies = LayerMask.GetMask("Player", "Deadbody", "HitCollider", "Ignore Raycast", "Water", "TransparentFX", "UI");
                mask = Physics.DefaultRaycastLayers & ~bodies;
            }
            return mask;
        }

        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 0f) return;
            Velocity += Physics.gravity * dt;
            Vector3 mid = Fast.TPoint(transform, Middle);
            Vector3 step = Velocity * dt;
            float len = step.magnitude;
            if (len > 1e-5f && Physics.Raycast(mid, step / len, out var hit, len + Rest, Mask(), QueryTriggerInteraction.Ignore))
            {
                Land(mid, hit);
                return;
            }
            transform.position += step;
            transform.RotateAround(Fast.TPoint(transform, Middle), Spin.normalized, Spin.magnitude * dt);
            if (Lost(transform.position.y)) Destroy(gameObject);
        }

        void Land(Vector3 mid, RaycastHit hit)
        {
            if (hit.normal.y < 0.5f)
            {
                Velocity = Vector3.ProjectOnPlane(Velocity, hit.normal) * 0.3f;
                Spin *= 0.5f;
                transform.position += hit.normal * Mathf.Max(0f, Rest - hit.distance);
                return;
            }
            transform.position += hit.point + hit.normal * Rest - mid;
            Vector3 along = Fast.TDir(transform, Along).normalized;
            Vector3 flat = Vector3.ProjectOnPlane(along, hit.normal);
            if (flat.sqrMagnitude > 1e-4f)
            {
                var turn = Quaternion.FromToRotation(along, flat.normalized);
                Vector3 m2 = Fast.TPoint(transform, Middle);
                transform.rotation = turn * transform.rotation;
                transform.position += m2 - Fast.TPoint(transform, Middle);
            }
            enabled = false;
        }
    }
}
