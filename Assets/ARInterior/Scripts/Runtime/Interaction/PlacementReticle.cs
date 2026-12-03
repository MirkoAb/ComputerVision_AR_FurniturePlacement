using ARInterior.Core;
using UnityEngine;

namespace ARInterior.Interaction
{
    /// <summary>What the centre circle currently shows.</summary>
    public enum ReticleState
    {
        /// <summary>AR unavailable: no camera view to aim at.</summary>
        Hidden = 0,
        /// <summary>No placeable surface under the screen centre: the circle floats in front of the camera, dimmed.</summary>
        Searching = 1,
        /// <summary>A floor/table (AR plane or LiDAR mesh) is under the centre: the circle lies flat on it.</summary>
        Surface = 2,
        /// <summary>Placed furniture is under the centre (and nothing is armed): accent colour = tap to select.</summary>
        Furniture = 3
    }

    /// <summary>
    /// Permanent centre circle of the camera view, in the spirit of iOS Measure: a thin ring with a constant on-screen
    /// size that lies flat on the surface under the screen centre (perspective shows the surface orientation), floats
    /// dimmed in front of the camera while no surface is found, and turns to the accent colour over furniture.
    /// It is a pure indicator: scanning runs independently of it. The + button places an armed item at its position.
    /// Cost: one surface raycast and at most one physics raycast per frame; the ring mesh is generated once.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlacementReticle : MonoBehaviour
    {
        [SerializeField] InteractionController m_Interaction;
        [SerializeField] Material m_Material;
        [Tooltip("Ring radius as an angle (radians) seen from the camera: constant on-screen size.")]
        [SerializeField, Range(0.01f, 0.1f)] float m_AngularRadius = 0.04f;
        [Tooltip("Ring line width as a fraction of the radius (thin outline).")]
        [SerializeField, Range(0.03f, 0.3f)] float m_LineWidth = 0.08f;
        [Tooltip("Distance of the floating circle while no surface is found (metres).")]
        [SerializeField, Range(0.2f, 2f)] float m_SearchDistance = 0.7f;
        [SerializeField, Range(0f, 0.3f)] float m_SmoothTime = 0.05f;
        [SerializeField] Color m_SurfaceColor = new Color(1f, 1f, 1f, 0.95f);
        [SerializeField] Color m_SearchingColor = new Color(1f, 1f, 1f, 0.45f);
        [SerializeField] Color m_FurnitureColor = new Color32(0xFF, 0xB0, 0x00, 0xF2);

        const int Segments = 64;
        const float SurfaceLift = 0.003f;
        static readonly int ColorId = Shader.PropertyToID("_Color");

        Transform m_Visual;
        MeshRenderer m_Renderer;
        Mesh m_Mesh;
        MaterialPropertyBlock m_Properties;
        Vector3 m_Velocity;
        Color m_Color;
        bool m_Placed;

        public ReticleState State { get; private set; } = ReticleState.Hidden;

        /// <summary>Hides the circle temporarily (e.g. while a photo is taken); it reappears when cleared.</summary>
        public bool Suppressed { get; set; }
        public bool IsVisible => State != ReticleState.Hidden;
        public Vector3 Position => m_Visual != null ? m_Visual.position : Vector3.zero;

        /// <summary>Screen point the circle stands for (placement with the + button uses it).</summary>
        public static Vector2 ScreenCentre => new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);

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

            var visual = new GameObject("Centre Reticle", typeof(MeshFilter), typeof(MeshRenderer));
            visual.transform.SetParent(transform, false);
            m_Visual = visual.transform;
            m_Mesh = BuildRing(1f - m_LineWidth);
            visual.GetComponent<MeshFilter>().sharedMesh = m_Mesh;
            m_Renderer = visual.GetComponent<MeshRenderer>();
            m_Renderer.sharedMaterial = m_Material;
            m_Renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            m_Renderer.receiveShadows = false;
            m_Properties = new MaterialPropertyBlock();
            m_Renderer.enabled = false;
        }

        void OnDisable()
        {
            State = ReticleState.Hidden;
            m_Placed = false;
            if (m_Renderer != null)
                m_Renderer.enabled = false;
        }

        void OnDestroy()
        {
            if (m_Mesh != null)
                Destroy(m_Mesh);
        }

        void LateUpdate()
        {
            if (m_Visual == null)
                return;
            var camera = m_Interaction.ViewCamera;
            var status = m_Interaction.StatusProvider;
            if (Suppressed || camera == null || status == null || IsUnavailable(status.Current.State))
            {
                Hide();
                return;
            }

            var cameraTransform = camera.transform;
            // Centre of the camera's own viewport (equals the screen centre on device; also right for render textures).
            var centre = new Vector2(camera.pixelWidth * 0.5f, camera.pixelHeight * 0.5f);
            var ray = camera.ScreenPointToRay(centre);
            var armed = m_Interaction.Placement != null && m_Interaction.Placement.IsArmed;
            Vector3 target;
            Quaternion rotation;
            ReticleState state;
            if (!armed && Physics.Raycast(ray, out var furnitureHit, m_Interaction.MaxPickDistance, m_Interaction.FurnitureMask,
                    QueryTriggerInteraction.Ignore))
            {
                state = ReticleState.Furniture;
                target = furnitureHit.point + furnitureHit.normal * SurfaceLift;
                rotation = Quaternion.FromToRotation(Vector3.up, furnitureHit.normal);
            }
            else if (m_Interaction.Surfaces != null && m_Interaction.Surfaces.TryRaycast(centre, out var surfaceHit))
            {
                state = ReticleState.Surface;
                target = surfaceHit.Pose.position + Vector3.up * SurfaceLift;
                rotation = SurfaceMath.FloorRotationFacing(cameraTransform.forward);
            }
            else
            {
                state = ReticleState.Searching;
                target = cameraTransform.position + cameraTransform.forward * m_SearchDistance;
                rotation = Quaternion.FromToRotation(Vector3.up, -cameraTransform.forward);
            }

            var dt = Time.unscaledDeltaTime;
            if (!m_Placed || m_SmoothTime <= 0f)
            {
                m_Visual.SetPositionAndRotation(target, rotation);
                m_Velocity = Vector3.zero;
                m_Color = ColorFor(state);
            }
            else
            {
                var position = Vector3.SmoothDamp(m_Visual.position, target, ref m_Velocity, m_SmoothTime, Mathf.Infinity, dt);
                m_Visual.SetPositionAndRotation(position, Quaternion.Slerp(m_Visual.rotation, rotation, 1f - Mathf.Exp(-dt * 25f)));
                m_Color = Color.Lerp(m_Color, ColorFor(state), 1f - Mathf.Exp(-dt * 14f));
            }

            // Constant on-screen size, like the Measure circle.
            var distance = Mathf.Max(0.05f, Vector3.Distance(cameraTransform.position, m_Visual.position));
            m_Visual.localScale = Vector3.one * (distance * m_AngularRadius);
            m_Properties.SetColor(ColorId, m_Color);
            m_Renderer.SetPropertyBlock(m_Properties);
            m_Renderer.enabled = true;
            m_Placed = true;
            State = state;
        }

        static bool IsUnavailable(ExperienceState state) =>
            state == ExperienceState.Unsupported || state == ExperienceState.Installing;

        Color ColorFor(ReticleState state)
        {
            switch (state)
            {
                case ReticleState.Surface: return m_SurfaceColor;
                case ReticleState.Furniture: return m_FurnitureColor;
                default: return m_SearchingColor;
            }
        }

        void Hide()
        {
            State = ReticleState.Hidden;
            m_Placed = false;
            if (m_Renderer != null && m_Renderer.enabled)
                m_Renderer.enabled = false;
        }

        /// <summary>Unit ring (outer radius 1) in the XZ plane, white vertex colours, up normals (UnlitColor shader).</summary>
        static Mesh BuildRing(float innerRadius)
        {
            var vertices = new Vector3[Segments * 2];
            var normals = new Vector3[Segments * 2];
            var colors = new Color32[Segments * 2];
            var indices = new int[Segments * 6];
            for (var i = 0; i < Segments; i++)
            {
                var angle = i * Mathf.PI * 2f / Segments;
                var direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                vertices[i * 2] = direction * innerRadius;
                vertices[i * 2 + 1] = direction;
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

            var mesh = new Mesh { name = "CentreReticleRing" };
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.colors32 = colors;
            mesh.triangles = indices;
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
