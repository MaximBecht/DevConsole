using UnityEngine.UIElements;
using UnityEngine;

namespace DevConsole
{
    public class TooltipController : MonoBehaviour
    {
        public UIDocument uiDocument;

        private Label tooltip;
        private VisualElement root;

        private void Awake()
        {
            root = uiDocument.rootVisualElement;
            tooltip = root.Q<Label>("Tooltip");

            // Example: assign custom hover behavior
            var hoverTarget = root.Q<TextField>(className: "textField");
            hoverTarget.RegisterCallback<MouseEnterEvent>(evt =>
            {
                tooltip.text = "This is a tooltip!";
                tooltip.style.visibility = Visibility.Visible;
            });
            hoverTarget.RegisterCallback<MouseLeaveEvent>(evt =>
            {
                tooltip.style.visibility = Visibility.Hidden;
            });
            root.RegisterCallback<MouseMoveEvent>(evt =>
            {
                tooltip.style.left = evt.mousePosition.x + 10;
                tooltip.style.top = evt.mousePosition.y + 10;
            });
        }

        public void AddTooltip(string guid, string tooltipText)
        {
            var hoverTarget = root.Q<Label>(name: guid);
            hoverTarget.RegisterCallback<MouseEnterEvent>(evt =>
            {
                tooltip.text = tooltipText;
                tooltip.style.visibility = Visibility.Visible;
            });
            hoverTarget.RegisterCallback<MouseLeaveEvent>(evt =>
            {
                tooltip.style.visibility = Visibility.Hidden;
            });
            root.RegisterCallback<MouseMoveEvent>(evt =>
            {
                tooltip.style.left = evt.mousePosition.x + 10;
                tooltip.style.top = evt.mousePosition.y + 10;
            });
        }
    }
}