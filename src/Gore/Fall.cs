using UnityEngine;

namespace Atsuko.Gore
{
    // A cut-off limb falling without physics (no collider: a box round a limb snagged on the body and the ragdoll and hung in the
    // air). It flies with gravity and spins; each step a ray from its middle finds the floor / world (never bodies), and it lies down
    // there, its middle 'rest' above the ground, turning flat along the ground as it settles.
    internal sealed class Fall : MonoBehaviour
    {
        public Vector3 Velocity, Spin;           // m/s, degrees/s
        public Vector3 Middle;                   // the limb's middle, in local space
        public Vector3 Along = Vector3.up;       // the limb's long side, in local space
        public float Rest = 0.05f;               // how far its middle lies above the floor
        static int mask = -2;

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
            Vector3 mid = transform.TransformPoint(Middle);
            Vector3 step = Velocity * dt;
            // into a wall or the floor on the way: stop there
            float len = step.magnitude;
            if (len > 1e-5f && Physics.Raycast(mid, step / len, out var hit, len + Rest, Mask(), QueryTriggerInteraction.Ignore))
            {
                Land(mid, hit);
                return;
            }
            transform.position += step;
            transform.RotateAround(transform.TransformPoint(Middle), Spin.normalized, Spin.magnitude * dt);
            if (transform.position.y < -1000f) Destroy(gameObject);
        }

        void Land(Vector3 mid, RaycastHit hit)
        {
            // a steep wall: slide down it instead of sticking
            if (hit.normal.y < 0.5f)
            {
                Velocity = Vector3.ProjectOnPlane(Velocity, hit.normal) * 0.3f;
                Spin *= 0.5f;
                transform.position += hit.normal * Mathf.Max(0f, Rest - hit.distance);
                return;
            }
            // flat-ish: lie down on it, the limb's long side along the ground
            transform.position += hit.point + hit.normal * Rest - mid;
            Vector3 along = transform.TransformDirection(Along).normalized;
            Vector3 flat = Vector3.ProjectOnPlane(along, hit.normal);
            if (flat.sqrMagnitude > 1e-4f)
            {
                var turn = Quaternion.FromToRotation(along, flat.normalized);
                Vector3 m2 = transform.TransformPoint(Middle);
                transform.rotation = turn * transform.rotation;
                transform.position += m2 - transform.TransformPoint(Middle);
            }
            enabled = false;
        }
    }
}
