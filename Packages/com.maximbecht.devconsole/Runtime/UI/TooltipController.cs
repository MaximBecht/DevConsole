using UnityEngine;
using UnityEngine.UIElements;

namespace MaximBecht.DevConsole
{
    /// <summary>Shows a floating tooltip (e.g. a log line's stack trace) while hovering an element.</summary>
    [RequireComponent(typeof(UIDocument))]
    public class TooltipController : MonoBehaviour
    {
        public UIDocument uiDocument;

        private Label tooltip;
        private VisualElement root;

        // Lazy: the document's tree may not exist yet in Awake (e.g. a duplicate console that is
        // being destroyed), and AddTooltip can be called before Start.
        private bool EnsureInitialized()
        {
            if (root != null) return tooltip != null;

            if (uiDocument == null) uiDocument = GetComponent<UIDocument>();
            root = uiDocument != null ? uiDocument.rootVisualElement : null;
            if (root == null) return false;

            tooltip = root.Q<Label>("Tooltip");
            // One position handler for the whole panel; registering it per line made every mouse
            // move cost O(lines) and leaked a callback per log message.
            root.RegisterCallback<PointerMoveEvent>(evt =>
            {
                if (tooltip == null) return;
                tooltip.style.left = evt.localPosition.x + 10;
                tooltip.style.top = evt.localPosition.y + 10;
            }, TrickleDown.TrickleDown);
            return tooltip != null;
        }

        private void Start() => EnsureInitialized();

        public void AddTooltip(VisualElement hoverTarget, string tooltipText)
        {
            if (hoverTarget == null || !EnsureInitialized()) return;

            hoverTarget.RegisterCallback<PointerEnterEvent>(_ =>
            {
                tooltip.text = tooltipText;
                tooltip.style.visibility = Visibility.Visible;
            });
            hoverTarget.RegisterCallback<PointerLeaveEvent>(_ => tooltip.style.visibility = Visibility.Hidden);
            // Removed lines (trimmed by maxLines or clear) must not leave a tooltip stuck on screen.
            hoverTarget.RegisterCallback<DetachFromPanelEvent>(_ => tooltip.style.visibility = Visibility.Hidden);
        }
    }
}
