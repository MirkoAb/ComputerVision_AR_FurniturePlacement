using ARInterior.Core;
using UnityEngine;

namespace ARInterior.Interaction
{
    /// <summary>
    /// The only scan visual left in the camera view: a small flat ring on the surface under the screen centre,
    /// shown only while a catalogue item is armed for placement and a placeable surface (plane or LiDAR mesh) is
    /// found there. Planes and the reconstructed mesh themselves are never drawn. One surface raycast per frame
    /// while armed, none otherwise; the ring mesh is generated once.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlacementReticle : MonoBehaviour
    {
        [SerializeField] InteractionController m_Interaction;
        [SerializeField] Material m_Material;
        [SerializeField, Range(0.03f, 0.3f)] float m_Radius = 0.09f;
        [SerializeField, Range(0.003f, 0.05f)] float m_Thickness = 0.012f;
        [Tooltip("Position smoothing time (seconds); hides raycast noise without lagging behind the camera.")]
        [SerializeField, Range(0f, 0.3f)] float m_SmoothTime = 0.06f;

        const int Segments = 48;
        const float SurfaceLift = 0.003f;

        Transform m_Visual;
        MeshRenderer m_Renderer;
        Mesh m_Mesh;
        Vector3 m_Velocity;
        bool m_Visible;

        public bool IsVisible => m_Visible;
        public Vector3 Position => m_Visual != null ? m_Visual.position : Vector3.zero;

        public void Configure(InteractionController interaction, Material material)
        {
            m_Interaction = interaction;
            m_Material = material;
        }

        void Awake()
        {
            if (m_Interaction == null || m_Material == null)
            {
                Debug.LogError($"{nameof(PlacementReticle)} on '{name}' needs an InteractionController and a material.", this);
                enabled = false;
                return;
            }

            var visual = new GameObject("Placement Reticle", typeof(MeshFilter), typeof(MeshRenderer));
            visual.transform.SetParent(transform, false);
            m_Visual = visual.transform;
            m_Mesh = BuildRing(m_Radius, m_Thickness);
            visual.GetComponent<MeshFilter>().sharedMesh = m_Mesh;
            m_Renderer = visual.GetComponent<MeshRenderer>();
            m_Renderer.sharedMaterial = m_Material;
            m_Renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            m_Renderer.receiveShadows = false;
            SetVisible(false);
        }

        void OnDisable() => SetVisible(false);

        void OnDestroy()
        {
            if (m_Mesh != null)
                Destroy(m_Mesh);
        }

        void LateUpdate()
        {
            if (m_Visual == null)
                return;
            var placement = m_Interaction.Placement;
            var surfaces = m_Interaction.Surfaces;
            var camera = m_Interaction.ViewCamera;
            var armed = placement != null && placement.ArmedItem != null && m_Interaction.StatusProvider != null &&
                        m_Interaction.StatusProvider.Current.AllowsInteraction;
            if (!armed || surfaces == null || camera == null ||
                !surfaces.TryRaycast(new Vector2(Screen.width * 0.5f, Screen.height * 0.5f), out var hit))
            {
                SetVisible(false);
                return;
            }

            var target = hit.Pose.position + Vector3.up * SurfaceLift;
            if (!m_Visible || m_SmoothTime <= 0f)
            {
                m_Visual.position = target;
                m_Velocity = Vector3.zero;
            }
            else
            {
                m_Visual.position = Vector3.SmoothDamp(m_Visual.position, target, ref m_Velocity, m_SmoothTime,
                    Mathf.Infinity, Time.unscaledDeltaTime);
            }

            m_Visual.rotation = SurfaceMath.FloorRotationFacing(camera.transform.forward);
            SetVisible(true);
        }

        void SetVisible(bool visible)
        {
            m_Visible = visible;
            if (m_Renderer != null && m_Renderer.enabled != visible)
                m_Renderer.enabled = visible;
        }

        /// <summary>Flat ring in the XZ plane with white vertex colours and up normals (UnlitColor shader).</summary>
        static Mesh BuildRing(float radius, float thickness)
        {
            var vertices = new Vector3[Segments * 2];
            var normals = new Vector3[Segments * 2];
            var colors = new Color32[Segments * 2];
            var indices = new int[Segments * 6];
            var inner = Mathf.Max(0.001f, radius - thickness);
            for (var i = 0; i < Segments; i++)
            {
                var angle = i * Mathf.PI * 2f / Segments;
                var direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                vertices[i * 2] = direction * inner;
                vertices[i * 2 + 1] = direction * radius;
                normals[i * 2] = normals[i * 2 + 1] = Vector3.up;
                colors[i * 2] = colors[i * 2 + 1] = new Color32(255, 255, 255, 255);
                var next = (i + 1) % Segments;
                var t = i * 6;
                // Clockwise seen from above = Unity front face, so the ring is visible from above (Cull Back).
                indices[t] = i * 2;
                indices[t + 1] = next * 2;
                indices[t + 2] = i * 2 + 1;
                indices[t + 3] = i * 2 + 1;
                indices[t + 4] = next * 2;
                indices[t + 5] = next * 2 + 1;
            }

            var mesh = new Mesh { name = "PlacementReticleRing" };
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.colors32 = colors;
            mesh.triangles = indices;
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
