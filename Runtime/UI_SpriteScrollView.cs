using UnityEngine;

namespace Gunter.SpriteScrollView
{
    // --------------------------------------------------
    // SpriteRenderer 기반 가로(Horizontal) 스크롤 뷰
    //  - UGUI ScrollView 를 Canvas 없이 SpriteRenderer 로 대체한다.
    //  - 클리핑 : 뷰포트에 SpriteMask 를 두고, 자식 아이템의 maskInteraction 을 자동 설정.
    //  - 입력   : 뷰포트 BoxCollider2D 영역 안에서 드래그(마우스/터치 공용).
    //  - 제스처 : 가로로 끌면 스크롤, 위로 끌면 IPullable 아이템에 뽑기(Pull) 위임.
    //  - 로직   : Content 이동 + 관성(inertia) + 경계 탄성(elastic) 을 직접 구현.
    // --------------------------------------------------
    [ExecuteAlways]
    [RequireComponent(typeof(BoxCollider2D))]
    public class UI_SpriteScrollView : MonoBehaviour
    {
        // --------------------------------------------------
        // Enums
        // --------------------------------------------------
        private enum EDragMode
        {
            None,
            Undecided,
            Scroll,
        }

        // --------------------------------------------------
        // Components
        // --------------------------------------------------
        [Header("References")]
        [SerializeField] private Transform content = null;
        [SerializeField] private Camera targetCamera = null;

        [Header("Viewport (World Units)")]
        [SerializeField] private float viewportWidth = 5f;
        [SerializeField] private float viewportHeight = 3f;

        [Header("Layout")]
        [SerializeField] private bool autoLayout = true;
        [SerializeField] private float spacing = 1.2f;
        [SerializeField] private float paddingStart = 0f;
        [SerializeField] private float paddingEnd = 0f;
        [SerializeField] private bool applyMaskInteraction = true;

        [Header("Scroll")]
        [SerializeField] private bool snapToItem = true;
        [SerializeField] private float settleSmoothTime = 0.15f;
        [SerializeField] private float momentum = 0.12f;
        [SerializeField] private float elasticLimit = 1.5f;

        [Header("Item Pull (뽑기)")]
        [SerializeField] private LayerMask itemLayerMask = ~0;
        [SerializeField] private Transform dragRoot = null;
        [SerializeField] private float decideThreshold = 0.15f;
        [SerializeField] private float pullThreshold = 0.4f;

        // --------------------------------------------------
        // Fields
        // --------------------------------------------------
        private BoxCollider2D viewportCollider = null;
        private EDragMode dragMode = EDragMode.None;
        private Vector2 pressWorld = Vector2.zero;
        private IPullable candidate = null;
        private float pointerPrevWorldX = 0f;
        private float velocity = 0f;
        private float minX = 0f;
        private float maxX = 0f;
        private float homeX = 0f;
        private float contentWidth = 0f;

        private bool settling = false;
        private float targetX = 0f;
        private float smoothVel = 0f;

        private Transform leavingItem = null;
        private int gapIndex = -1;
        private float gapFill = 0f;

        // --------------------------------------------------
        // Properties
        // --------------------------------------------------
        public Transform Content => content;

        // --------------------------------------------------
        // Unity
        // --------------------------------------------------
        private void Awake()
        {
            viewportCollider = GetComponent<BoxCollider2D>();
            viewportCollider.isTrigger = true;
            if (targetCamera == null) targetCamera = Camera.main;
        }

        private void OnValidate()
        {
            var col = GetComponent<BoxCollider2D>();
            if (col != null) col.size = new Vector2(viewportWidth, viewportHeight);
        }

        private void Start()
        {
            viewportCollider.size = new Vector2(viewportWidth, viewportHeight);
            if (content != null) homeX = content.localPosition.x;
            if (autoLayout) Rebuild();
            else RecalculateBounds();
        }

        private void Update()
        {
            if (!Application.isPlaying)
            {
                EditorRelayoutIfDirty();
                return;
            }

            HandlePointer();
            if (leavingItem != null) UpdateGap();
            if (dragMode != EDragMode.Scroll && settling) UpdateSettle();
        }

        // --------------------------------------------------
        // Editor Layout
        // --------------------------------------------------
        private int _lastCount = -1;
        private float _lastSpacing, _lastPadStart, _lastPadEnd;

        private void EditorRelayoutIfDirty()
        {
            if (content == null) return;

            bool changed =
                content.childCount != _lastCount ||
                !Mathf.Approximately(spacing, _lastSpacing) ||
                !Mathf.Approximately(paddingStart, _lastPadStart) ||
                !Mathf.Approximately(paddingEnd, _lastPadEnd);
            if (!changed) return;

            _lastCount = content.childCount;
            _lastSpacing = spacing;
            _lastPadStart = paddingStart;
            _lastPadEnd = paddingEnd;

            Rebuild();
        }

        // --------------------------------------------------
        // Public API
        // --------------------------------------------------
        public void Rebuild()
        {
            if (content == null) return;

            int j = 0;
            for (int i = 0; i < content.childCount; i++)
            {
                var child = content.GetChild(i);
                if (!child.gameObject.activeSelf) continue;

                float baseX = paddingStart + j * spacing;
                float openExtra = (gapIndex >= 0 && j >= gapIndex) ? spacing : 0f;
                float finalX = Mathf.Lerp(baseX + openExtra, baseX, gapFill);

                child.localPosition = new Vector3(finalX, 0f, child.localPosition.z);
                j++;

                if (applyMaskInteraction)
                {
                    var sr = child.GetComponent<SpriteRenderer>();
                    if (sr != null) sr.maskInteraction = SpriteMaskInteraction.VisibleInsideMask;
                }
            }

            RecalculateBounds();
        }

        public void DetachItem(Transform item)
        {
            if (item == null) return;

            gapIndex = item.GetSiblingIndex();
            leavingItem = item;
            gapFill = 0f;

            item.SetParent(dragRoot, true);
            Rebuild();
        }

        public void ReturnItem(Transform item, int siblingIndex)
        {
            if (item == null || content == null) return;

            leavingItem = null;
            gapIndex = -1;
            gapFill = 0f;

            item.SetParent(content, true);
            int idx = Mathf.Clamp(siblingIndex, 0, content.childCount - 1);
            item.SetSiblingIndex(idx);
            Rebuild();
        }

        public Vector3 GetSlotWorldPosition(int layoutIndex)
        {
            if (content == null) return transform.position;
            float x = paddingStart + layoutIndex * spacing;
            return content.TransformPoint(new Vector3(x, 0f, 0f));
        }

        public void EndLeaving()
        {
            leavingItem = null;
            gapIndex = -1;
            gapFill = 0f;
            Rebuild();
        }

        // --------------------------------------------------
        // Internal - Gap Animation
        // --------------------------------------------------
        private void UpdateGap()
        {
            float topEdge = transform.position.y + viewportHeight * 0.5f;
            float outDist = leavingItem.position.y - topEdge;
            float range = Mathf.Max(0.01f, spacing);
            float f = Mathf.Clamp01(outDist / range);

            if (!Mathf.Approximately(f, gapFill))
            {
                gapFill = f;
                Rebuild();
            }
        }

        // --------------------------------------------------
        // Internal - Bounds
        // --------------------------------------------------
        private void RecalculateBounds()
        {
            int count = 0;
            if (content != null)
            {
                for (int i = 0; i < content.childCount; i++)
                    if (content.GetChild(i).gameObject.activeSelf) count++;
            }

            contentWidth = paddingStart + count * spacing + paddingEnd;

            float scrollable = Mathf.Max(0f, contentWidth - viewportWidth);
            maxX = homeX;
            minX = homeX - scrollable;
        }

        // --------------------------------------------------
        // Internal - Input / Gesture
        // --------------------------------------------------
        private void HandlePointer()
        {
            if (SPointer.Down)
            {
                Vector2 wp = ScreenToWorld(SPointer.Position);
                if (!viewportCollider.OverlapPoint(wp)) return;

                pressWorld = wp;
                pointerPrevWorldX = wp.x;
                velocity = 0f;
                settling = false;

                candidate = null;
                var hits = Physics2D.OverlapPointAll(wp, itemLayerMask);
                for (int i = 0; i < hits.Length; i++)
                {
                    var d = hits[i].GetComponentInParent<IPullable>();
                    if (d != null) { candidate = d; break; }
                }
                dragMode = EDragMode.Undecided;
            }
            else if (SPointer.Held && dragMode != EDragMode.None)
            {
                Vector2 wp = ScreenToWorld(SPointer.Position);

                if (dragMode == EDragMode.Undecided)
                {
                    float dx = wp.x - pressWorld.x;
                    float dy = wp.y - pressWorld.y;

                    if (candidate != null && dy > pullThreshold && dy >= Mathf.Abs(dx))
                    {
                        candidate.BeginPull(this, targetCamera, pressWorld);
                        dragMode = EDragMode.None;
                        candidate = null;
                        return;
                    }

                    if (Mathf.Abs(dx) > decideThreshold)
                    {
                        dragMode = EDragMode.Scroll;
                        pointerPrevWorldX = wp.x;
                    }
                }

                if (dragMode == EDragMode.Scroll)
                {
                    float delta = wp.x - pointerPrevWorldX;
                    pointerPrevWorldX = wp.x;

                    MoveContent(delta, true);

                    if (Time.deltaTime > 0f)
                        velocity = Mathf.Lerp(velocity, delta / Time.deltaTime, 0.5f);
                }
            }
            else if (SPointer.Up)
            {
                if (dragMode == EDragMode.Scroll) BeginSettle();
                dragMode = EDragMode.None;
                candidate = null;
            }
        }

        // --------------------------------------------------
        // Internal - Movement
        // --------------------------------------------------
        private void MoveContent(float delta, bool elastic)
        {
            if (content == null) return;

            float x = content.localPosition.x + delta;

            if (elastic)
            {
                if (x > maxX) x = maxX + RubberBand(x - maxX);
                else if (x < minX) x = minX - RubberBand(minX - x);
            }
            else
            {
                x = Mathf.Clamp(x, minX, maxX);
            }

            content.localPosition = new Vector3(x, content.localPosition.y, content.localPosition.z);
        }

        private float RubberBand(float over)
        {
            return elasticLimit * (1f - 1f / (over / elasticLimit + 1f));
        }

        private void BeginSettle()
        {
            if (content == null) return;

            float predicted = content.localPosition.x + velocity * momentum;
            targetX = ComputeSnap(predicted);
            smoothVel = velocity;
            settling = true;
        }

        private float ComputeSnap(float x)
        {
            float clamped = Mathf.Clamp(x, minX, maxX);
            if (!snapToItem || spacing <= 0f) return clamped;

            float steps = Mathf.Round((maxX - clamped) / spacing);
            float snapped = maxX - steps * spacing;
            return Mathf.Clamp(snapped, minX, maxX);
        }

        private void UpdateSettle()
        {
            if (content == null) { settling = false; return; }

            float x = content.localPosition.x;
            x = Mathf.SmoothDamp(x, targetX, ref smoothVel, settleSmoothTime);

            if (Mathf.Abs(x - targetX) < 0.001f && Mathf.Abs(smoothVel) < 0.01f)
            {
                x = targetX;
                smoothVel = 0f;
                settling = false;
            }

            content.localPosition = new Vector3(x, content.localPosition.y, content.localPosition.z);
        }

        private Vector2 ScreenToWorld(Vector3 screen)
        {
            if (targetCamera == null) targetCamera = Camera.main;
            Vector3 w = targetCamera.ScreenToWorldPoint(screen);
            return new Vector2(w.x, w.y);
        }

        // --------------------------------------------------
        // Gizmos
        // --------------------------------------------------
        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.cyan;
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(Vector3.zero, new Vector3(viewportWidth, viewportHeight, 0f));
        }
    }
}
