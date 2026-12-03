using System;
using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;

namespace ARInterior.UI
{
    /// <summary>
    /// Swipe-down-to-close for a bottom sheet, started on its drag handle only (this component sits on the handle's
    /// touch area, outside the list's ScrollRect, so it never competes with list scrolling). The sheet follows the
    /// finger downwards (never above its rest position); on release it closes with a short slide when it travelled
    /// at least <see cref="m_DismissFraction"/> of its height or was flicked down fast, otherwise it springs back.
    /// The sheet's height never changes. Opening plays a short slide-up.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SheetDismissGesture : MonoBehaviour, IInitializePotentialDragHandler, IBeginDragHandler,
        IDragHandler, IEndDragHandler
    {
        [SerializeField] RectTransform m_Sheet;
        [SerializeField, Range(0.1f, 0.6f)] float m_DismissFraction = 0.25f;
        [Tooltip("Downward release speed (canvas units per second) that closes the sheet even after a short drag.")]
        [SerializeField, Min(100f)] float m_FlickSpeed = 1500f;
        [SerializeField, Range(0.05f, 0.6f)] float m_AnimationTime = 0.22f;

        Vector2 m_RestPosition;
        bool m_HasRest;
        bool m_Dragging;
        float m_Velocity;
        Coroutine m_Animation;
        Canvas m_Canvas;

        /// <summary>Raised once the sheet has slid out after a successful swipe.</summary>
        public event Action Dismissed;

        public bool IsDragging => m_Dragging;
        public bool IsAnimating => m_Animation != null;

        /// <summary>How far the sheet is below its rest position (canvas units, ≥ 0).</summary>
        public float Offset => m_HasRest && m_Sheet != null ? m_RestPosition.y - m_Sheet.anchoredPosition.y : 0f;

        public float DismissDistance => m_Sheet != null ? m_Sheet.rect.height * m_DismissFraction : 0f;

        public void Configure(RectTransform sheet) => m_Sheet = sheet;

        void Awake()
        {
            if (m_Sheet == null)
            {
                Debug.LogError($"{nameof(SheetDismissGesture)} on '{name}' has no sheet.", this);
                enabled = false;
                return;
            }

            m_RestPosition = m_Sheet.anchoredPosition;
            m_HasRest = true;
            m_Canvas = GetComponentInParent<Canvas>();
        }

        void OnEnable()
        {
            if (!m_HasRest)
                return;
            // Slide up from just below the screen edge on every open.
            m_Dragging = false;
            m_Sheet.anchoredPosition = m_RestPosition - new Vector2(0f, m_Sheet.rect.height);
            Animate(m_RestPosition, null);
        }

        void OnDisable()
        {
            StopAnimation();
            m_Dragging = false;
            if (m_HasRest)
                m_Sheet.anchoredPosition = m_RestPosition;
        }

        public void OnInitializePotentialDrag(PointerEventData eventData) => eventData.useDragThreshold = true;

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (!m_HasRest)
                return;
            StopAnimation();
            m_Dragging = true;
            m_Velocity = 0f;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!m_Dragging)
                return;
            var scale = m_Canvas != null ? Mathf.Max(0.01f, m_Canvas.rootCanvas.scaleFactor) : 1f;
            DragBy(eventData.delta.y / scale, Time.unscaledDeltaTime);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (!m_Dragging)
                return;
            m_Dragging = false;
            Release();
        }

        /// <summary>Moves the sheet by a vertical delta (canvas units, negative = down). Used by the drag events.</summary>
        public void DragBy(float deltaY, float deltaTime)
        {
            var position = m_Sheet.anchoredPosition;
            position.y = Mathf.Min(m_RestPosition.y, position.y + deltaY);
            m_Sheet.anchoredPosition = position;
            if (deltaTime > 1e-4f)
                m_Velocity = Mathf.Lerp(m_Velocity, deltaY / deltaTime, 0.5f);
        }

        /// <summary>Finishes a drag: close when far or fast enough, otherwise spring back.</summary>
        public void Release()
        {
            var travel = Offset;
            var flicked = -m_Velocity >= m_FlickSpeed && travel > 8f;
            if (travel >= DismissDistance || flicked)
                Animate(m_RestPosition - new Vector2(0f, m_Sheet.rect.height + 40f), () => Dismissed?.Invoke());
            else
                Animate(m_RestPosition, null);
        }

        void Animate(Vector2 target, Action done)
        {
            StopAnimation();
            if (!isActiveAndEnabled)
            {
                m_Sheet.anchoredPosition = target;
                done?.Invoke();
                return;
            }

            m_Animation = StartCoroutine(AnimateRoutine(target, done));
        }

        IEnumerator AnimateRoutine(Vector2 target, Action done)
        {
            var start = m_Sheet.anchoredPosition;
            var elapsed = 0f;
            while (elapsed < m_AnimationTime)
            {
                elapsed += Time.unscaledDeltaTime;
                var t = Mathf.Clamp01(elapsed / m_AnimationTime);
                t = 1f - (1f - t) * (1f - t) * (1f - t); // ease-out cubic
                m_Sheet.anchoredPosition = Vector2.LerpUnclamped(start, target, t);
                yield return null;
            }

            m_Sheet.anchoredPosition = target;
            m_Animation = null;
            done?.Invoke();
        }

        void StopAnimation()
        {
            if (m_Animation == null)
                return;
            StopCoroutine(m_Animation);
            m_Animation = null;
        }
    }
}
