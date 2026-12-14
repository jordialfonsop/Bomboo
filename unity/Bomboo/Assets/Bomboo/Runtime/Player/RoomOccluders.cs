using Meta.XR.MRUtilityKit;
using UnityEngine;
using UnityEngine.Rendering;

namespace Bomboo.Player
{
    /// <summary>
    /// Makes the real furniture hide the virtual museum: an invisible, depth-only box over each piece of furniture
    /// in the Space Setup layout (a desk, a sofa, a shelf...). Passthrough still shows through it; anything virtual
    /// behind it is hidden, as it would be behind the real thing. Walls, floor and ceiling get none, so the portal
    /// galleries behind the walls and the Maat's pit below the floor still show.
    /// </summary>
    public static class RoomOccluders
    {
        const string Name = "Bomboo Real Occluder";
        /// <summary>How much smaller than the scanned box: scans run a little large, and a virtual piece set just
        /// beside the furniture shouldn't be clipped.</summary>
        const float Shrink = 0.02f;

        static Material _material;

        /// <summary>The depth-only material that stands in for real surfaces (furniture, the floor round a pit).</summary>
        public static Material Material
        {
            get
            {
                if (!_material)
                {
                    var shader = Resources.Load<Shader>("BombooRealOccluder");
                    if (shader) _material = new Material(shader) { name = "Real Occluder", enableInstancing = true };
                }
                return _material;
            }
        }

        /// <summary>Adds (or rebuilds) the occluders for every furniture volume in the room. Returns how many.</summary>
        public static int Build(RoomSpace space)
        {
            if (!Material) { Debug.LogWarning("[Bomboo] Occlusion: the occluder shader is missing"); return 0; }
            int n = 0;
            foreach (var anchor in space.Furniture)
            {
                var old = anchor.transform.Find(Name);
                if (old) Object.Destroy(old.gameObject);
                var b = anchor.VolumeBounds.Value;
                var size = b.size - Vector3.one * (2 * Shrink);
                if (size.x <= 0 || size.y <= 0 || size.z <= 0) continue;

                var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.Destroy(box.GetComponent<Collider>());
                box.name = Name;
                box.transform.SetParent(anchor.transform, false);
                box.transform.localPosition = b.center;
                box.transform.localRotation = Quaternion.identity;
                box.transform.localScale = size;
                var r = box.GetComponent<MeshRenderer>();
                r.sharedMaterial = _material;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.lightProbeUsage = LightProbeUsage.Off;
                r.reflectionProbeUsage = ReflectionProbeUsage.Off;
                n++;
            }
            Debug.Log($"[Bomboo] Occlusion: {n} pieces of real furniture hide what's behind them");
            FurnitureGuard.Build(space);
            return n;
        }
    }
}
