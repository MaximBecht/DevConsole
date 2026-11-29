using UnityEngine;
using UnityEngine.UIElements;

namespace MaximBecht.DevConsole
{
    /// <summary>Shows a floating tooltip (e.g. the frame that logged a line) while hovering an element.</summary>
    [RequireComponent(typeof(PanelRenderer))]
    public class TooltipController : MonoBehaviour
    {
        public PanelRenderer panelRenderer;

        private Label tooltip;
        private VisualElement root;
        private int uiVersion = -1;

        private void Awake()
        {
            if (panelRenderer == null) panelRenderer = GetComponent<PanelRenderer>();
            panelRenderer.RegisterUIReloadCallback(OnUIReload);
        }

        private void OnDestroy()
        {
            if (panelRenderer != null) panelRenderer.UnregisterUIReloadCallback(OnUIReload);
            if (root != null) root.UnregisterCallback<PointerMoveEvent>(OnPointerMove, TrickleDown.TrickleDown);
        }

        private void OnUIReload(PanelRenderer renderer, VisualElement newRoot, int version)
        {
            if (version == uiVersion) return;
            uiVersion = version;

            if (root != null) root.UnregisterCallback<PointerMoveEvent>(OnPointerMove, TrickleDown.TrickleDown);
            root = newRoot;
            tooltip = root.Q<Label>("Tooltip");
            // One position handler for the whole panel; registering it per line made every mouse
            // move cost O(lines) and leaked a callback per log message.
            root.RegisterCallback<PointerMoveEvent>(OnPointerMove, TrickleDown.TrickleDown);
        }

        private void OnPointerMove(PointerMoveEvent evt)
        {
            if (tooltip == null) return;
            tooltip.style.left = evt.localPosition.x + 10;
            tooltip.style.top = evt.localPosition.y + 10;
        }

        /// <summary>Hides the tooltip until the pointer enters an element again (e.g. when a menu opens).</summary>
        public void Hide()
        {
            if (tooltip != null) tooltip.style.visibility = Visibility.Hidden;
        }

        internal bool IsVisible => tooltip != null && tooltip.style.visibility == Visibility.Visible;
        internal string Text => tooltip?.text;

        public void AddTooltip(VisualElement hoverTarget, string tooltipText) => AddTooltip(hoverTarget, () => tooltipText);

        /// <summary>
        /// Registers a tooltip whose text is read each time the pointer enters, so recycled elements
        /// (list rows bound to different items) show the current text. Empty text shows nothing.
        /// </summary>
        public void AddTooltip(VisualElement hoverTarget, System.Func<string> tooltipText)
        {
            if (hoverTarget == null || tooltip == null || tooltipText == null) return;

            hoverTarget.RegisterCallback<PointerEnterEvent>(_ =>
            {
                string text = tooltipText();
                if (string.IsNullOrEmpty(text)) return;
                tooltip.text = text;
                tooltip.style.visibility = Visibility.Visible;
            });
            hoverTarget.RegisterCallback<PointerLeaveEvent>(_ => tooltip.style.visibility = Visibility.Hidden);
            // Removed lines (trimmed by maxLines or clear) must not leave a tooltip stuck on screen.
            hoverTarget.RegisterCallback<DetachFromPanelEvent>(_ => tooltip.style.visibility = Visibility.Hidden);
        }
    }
}
