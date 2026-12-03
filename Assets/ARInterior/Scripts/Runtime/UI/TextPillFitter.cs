using TMPro;
using UnityEngine;

namespace ARInterior.UI
{
    /// <summary>
    /// Sizes a centre-anchored pill to its text, so the pill and its centred text stay symmetric on the screen axis
    /// for any string and any iPhone width (instead of a fixed-width pill with offset content). Width = widest label
    /// + horizontal padding, clamped to [min, max] and to the parent width; optional height for wrapped text.
    /// Refits only when a label's text or the parent width changes.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TextPillFitter : MonoBehaviour
    {
        [SerializeField] TMP_Text[] m_Labels = new TMP_Text[0];
        [Tooltip("Total horizontal (x) and vertical (y) padding around the text, in canvas units.")]
        [SerializeField] Vector2 m_Padding = new Vector2(48f, 24f);
        [SerializeField, Min(0f)] float m_MinWidth;
        [SerializeField, Min(1f)] float m_MaxWidth = 900f;
        [SerializeField] bool m_FitHeight;
        [SerializeField, Min(0f)] float m_MinHeight;

        string[] m_Seen = new string[0];
        float m_SeenParentWidth = -1f;

        public void Configure(TMP_Text[] labels, Vector2 padding, float minWidth, float maxWidth, bool fitHeight, float minHeight)
        {
            m_Labels = labels;
            m_Padding = padding;
            m_MinWidth = minWidth;
            m_MaxWidth = maxWidth;
            m_FitHeight = fitHeight;
            m_MinHeight = minHeight;
        }

        void OnEnable() => Fit();

        void LateUpdate()
        {
            if (NeedsFit())
                Fit();
        }

        bool NeedsFit()
        {
            if (m_Seen.Length != m_Labels.Length || !Mathf.Approximately(ParentWidth(), m_SeenParentWidth))
                return true;
            for (var i = 0; i < m_Labels.Length; i++)
            {
                if (m_Labels[i] != null && !ReferenceEquals(m_Labels[i].text, m_Seen[i]) && m_Labels[i].text != m_Seen[i])
                    return true;
            }

            return false;
        }

        float ParentWidth()
        {
            var parent = transform.parent as RectTransform;
            return parent != null ? parent.rect.width : m_MaxWidth;
        }

        /// <summary>Recomputes the pill size now.</summary>
        public void Fit()
        {
            var rect = (RectTransform)transform;
            var parentWidth = ParentWidth();
            var available = Mathf.Max(m_MinWidth, Mathf.Min(m_MaxWidth, parentWidth));
            var textMax = Mathf.Max(1f, available - m_Padding.x);
            float width = 0f, height = 0f;
            if (m_Seen.Length != m_Labels.Length)
                m_Seen = new string[m_Labels.Length];
            for (var i = 0; i < m_Labels.Length; i++)
            {
                var label = m_Labels[i];
                m_Seen[i] = label != null ? label.text : null;
                if (label == null || !label.gameObject.activeSelf || string.IsNullOrEmpty(label.text))
                    continue;
                var size = label.GetPreferredValues(label.text, textMax, 0f);
                width = Mathf.Max(width, Mathf.Min(size.x, textMax));
                height += size.y;
            }

            m_SeenParentWidth = parentWidth;
            rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, Mathf.Clamp(width + m_Padding.x, m_MinWidth, available));
            if (m_FitHeight)
                rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, Mathf.Max(m_MinHeight, height + m_Padding.y));
        }
    }
}
