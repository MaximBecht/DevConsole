using UnityEngine;
using UnityEngine.UIElements;

namespace DevConsole
{
    /// <summary>Shows a floating tooltip (e.g. a log line's stack trace) while hovering an element.</summary>
    [RequireComponent(typeof(UIDocument))]
    public class TooltipController : MonoBehaviour
    {
        public UIDocument uiDocument;

        private Label tooltip;
        private VisualElement root;

        private void Awake()
        {
            if (uiDocument == null) uiDocument = GetComponent<UIDocument>();
            root = uiDocument.rootVisualElement;
            tooltip = root.Q<Label>("Tooltip");

            // One position handler for the whole panel; registering it per line made every mouse
            // move cost O(lines) and leaked a callback per log message.
            root.RegisterCallback<PointerMoveEvent>(evt =>
            {
                if (tooltip == null) return;
                tooltip.style.left = evt.localPosition.x + 10;
                tooltip.style.top = evt.localPosition.y + 10;
            }, TrickleDown.TrickleDown);
        }

        public void AddTooltip(VisualElement hoverTarget, string tooltipText)
        {
            if (hoverTarget == null || tooltip == null) return;

            hoverTarget.RegisterCallback<PointerEnterEvent>(_ =>
            {
                tooltip.text = tooltipText;
                tooltip.style.visibility = Visibility.Visible;
            });
            hoverTarget.RegisterCallback<PointerLeaveEvent>(_ => tooltip.style.visibility = Visibility.Hidden);
            // Removed lines (trimmed by maxLines or Clear) must not leave a tooltip stuck on screen.
            hoverTarget.RegisterCallback<DetachFromPanelEvent>(_ => tooltip.style.visibility = Visibility.Hidden);
        }

        /// <summary>Kept for compatibility: looks the element up by name.</summary>
        public void AddTooltip(string elementName, string tooltipText)
        {
            AddTooltip(root?.Q<VisualElement>(name: elementName), tooltipText);
        }
    }
}
