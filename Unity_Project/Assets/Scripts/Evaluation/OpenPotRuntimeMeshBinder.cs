using UnityEngine;

namespace VirtualPlantCaretaker.Evaluation
{
    /// <summary>
    /// Lightweight runtime/editor binder attached to scene-built open terracotta pots so that
    /// reloading a saved scene from disk (or booting a standalone IL2CPP player) automatically
    /// regenerates the procedural hollow planter and recessed soil meshes cleanly without relying
    /// on unsaved temporary mesh asset references.
    /// Lives in its own matching script file so Unity serializes a standard MonoScript asset GUID.
    /// Owned by Member 5 (Evaluation, UI &amp; Scene Assembly).
    /// </summary>
    [ExecuteAlways]
    public class OpenPotRuntimeMeshBinder : MonoBehaviour
    {
        public enum PartKind
        {
            HollowTerracottaPot = 0,
            RecessedSoilDisk = 1
        }

        [SerializeField] private PartKind partKind = PartKind.HollowTerracottaPot;
        [SerializeField] private float potHeight = OpenPotPresentation.DefaultPotHeight;
        [SerializeField] private float soilRecess = OpenPotPresentation.DefaultSoilRecess;
        [SerializeField] private float radiusScale = 1.0f;

        private Mesh ownedRuntimeMesh;
        private PartKind builtPartKind = (PartKind)(-1);

        public void Configure(
            PartKind kind,
            float height = OpenPotPresentation.DefaultPotHeight,
            float recess = OpenPotPresentation.DefaultSoilRecess,
            float radScale = 1.0f)
        {
            float clampedRad = Mathf.Clamp(radScale, 0.35f, 2.0f);
            if (partKind != kind
                || !Mathf.Approximately(potHeight, height)
                || !Mathf.Approximately(soilRecess, recess)
                || !Mathf.Approximately(radiusScale, clampedRad))
            {
                ReleaseOwnedMesh();
            }
            partKind = kind;
            potHeight = height;
            soilRecess = recess;
            radiusScale = clampedRad;
            EnsureMeshBound();
        }

        private void OnEnable()
        {
            EnsureMeshBound();
        }

        private void OnDestroy()
        {
            ReleaseOwnedMesh();
        }

        public void EnsureMeshBound()
        {
            MeshFilter mf = GetComponent<MeshFilter>();
            if (mf == null) return;

            if (ownedRuntimeMesh != null && builtPartKind != partKind)
            {
                ReleaseOwnedMesh();
            }

            if (ownedRuntimeMesh == null)
            {
                float rs = radiusScale > 0.1f ? radiusScale : 1.0f;
                ownedRuntimeMesh = partKind == PartKind.HollowTerracottaPot
                    ? OpenPotPresentation.CreateHollowTerracottaPotMesh(potHeight, OpenPotPresentation.RadialSegments, rs)
                    : OpenPotPresentation.CreateRecessedSoilDiskMesh(OpenPotPresentation.DefaultSoilRadius * rs);
                ownedRuntimeMesh.hideFlags = HideFlags.DontSave;
                builtPartKind = partKind;
            }

            mf.sharedMesh = ownedRuntimeMesh;

            if (partKind == PartKind.HollowTerracottaPot)
            {
                MeshCollider mc = GetComponent<MeshCollider>();
                if (mc != null && mc.sharedMesh != ownedRuntimeMesh)
                {
                    mc.sharedMesh = ownedRuntimeMesh;
                }
            }
        }

        private void ReleaseOwnedMesh()
        {
            if (ownedRuntimeMesh != null)
            {
                MeshFilter mf = GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh == ownedRuntimeMesh)
                {
                    mf.sharedMesh = null;
                }
                MeshCollider mc = GetComponent<MeshCollider>();
                if (mc != null && mc.sharedMesh == ownedRuntimeMesh)
                {
                    mc.sharedMesh = null;
                }

                if (Application.isPlaying) Destroy(ownedRuntimeMesh);
                else DestroyImmediate(ownedRuntimeMesh);
                ownedRuntimeMesh = null;
            }
        }
    }
}
