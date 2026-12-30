using UnityEngine;

namespace SlimeCorralSpawn.Placement
{
    /// <summary>
    /// Pega un ghost a la cara que mirás usando OBB local (no AABB mundo).
    /// El AABB de una viga rotada es enorme y la dejaba metros lejos de la pared.
    /// </summary>
    internal static class SurfaceContact
    {
        // Ignore runtime helpers (including the anti-escape hulls) for aiming.
        // Never modify physics layers or colliders on vanilla objects.
        internal static bool Surface(Collider col, Transform preview=null)
        {
            if (col == null || col.isTrigger || !col.enabled || col.gameObject.layer == 2 ||
                !col.gameObject.activeInHierarchy || col.gameObject.name=="SCS_BarrierBox") return false;
            if (preview!=null && col.transform.IsChildOf(preview)) return false;
            var player=Il2Cpp.SceneContext.Instance?.Player;
            if (player!=null && col.transform.IsChildOf(player.transform)) return false;
            if (col.attachedRigidbody!=null && !col.attachedRigidbody.isKinematic) return false;
            return col.GetComponentInParent<Il2Cpp.IdentifiableActor>()==null;
        }

        internal static bool Aim(Ray ray,out RaycastHit hit,float max,Transform preview=null)
        {
            hit=default;
            bool found=false;
            var hits=Physics.RaycastAll(ray,max,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            if(hits!=null) foreach(var h in hits) {
                if(h.distance<.04f || h.distance>max || !Surface(h.collider,preview)) continue;
                hit=h;max=h.distance;found=true;
            }
            return found;
        }

        /// <summary>
        /// Con rotación/escala ya aplicadas y el pivote en <paramref name="hitPoint"/>,
        /// desplaza el pivote para que la cara del OBB toque el plano (hit, normal).
        /// </summary>
        internal static Vector3 StickToHit(Transform root, Vector3 hitPoint, Vector3 normal)
        {
            if (root == null) return hitPoint;
            Vector3 n = normal.sqrMagnitude > 1e-8f ? normal.normalized : Vector3.up;
            // Project each visible mesh separately. Renderer bounds may include
            // particles, hidden LODs or the shader's wind displacement allowance.
            float minDot = float.PositiveInfinity;
            foreach(var filter in root.GetComponentsInChildren<MeshFilter>(false))
            {
                if(filter==null || filter.sharedMesh==null) continue;
                var r=filter.GetComponent<MeshRenderer>();
                if(r==null || !r.enabled || r.forceRenderingOff)continue;
                var b=filter.sharedMesh.bounds;
                var t=filter.transform;
                var e=b.extents;
                float d=Vector3.Dot(t.TransformPoint(b.center)-hitPoint,n)
                    - Mathf.Abs(Vector3.Dot(t.TransformVector(Vector3.right),n))*e.x
                    - Mathf.Abs(Vector3.Dot(t.TransformVector(Vector3.up),n))*e.y
                    - Mathf.Abs(Vector3.Dot(t.TransformVector(Vector3.forward),n))*e.z;
                if(float.IsFinite(d)) minDot=Mathf.Min(minDot,d);
            }
            if (!float.IsFinite(minDot)) return hitPoint;
            // minDot negativo: la pieza atraviesa el plano → empujar hacia +n hasta que toque.
            return hitPoint - n * minDot;
        }

        /// <summary>Ejes de deslizamiento sobre la cara (derecha / arriba de la cámara proyectados).</summary>
        internal static void SlideAxes(Vector3 normal, Camera cam, out Vector3 right, out Vector3 up)
        {
            Vector3 n = normal.sqrMagnitude > 1e-8f ? normal.normalized : Vector3.up;
            Vector3 camR = cam != null ? cam.transform.right : Vector3.right;
            Vector3 camU = cam != null ? cam.transform.up : Vector3.up;
            right = Vector3.ProjectOnPlane(camR, n);
            if (right.sqrMagnitude < 1e-6f) right = Vector3.ProjectOnPlane(Vector3.right, n);
            if (right.sqrMagnitude < 1e-6f) right = Vector3.Cross(n, Vector3.forward);
            right.Normalize();
            up = Vector3.ProjectOnPlane(camU, n);
            if (up.sqrMagnitude < 1e-6f) up = Vector3.Cross(n, right);
            up.Normalize();
        }

    }
}
