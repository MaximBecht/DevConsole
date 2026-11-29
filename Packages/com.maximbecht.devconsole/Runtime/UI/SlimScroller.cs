using UnityEngine.UIElements;

namespace MaximBecht.DevConsole
{
    /// <summary>
    /// Gives a scroll view's vertical bar the slim console style (<c>.dc-scroller</c> in DevConsole.uss)
    /// and brightens it while the user scrolls: on the wheel, while the bar is pressed or dragged, while
    /// a touch drags the content, and for <see cref="ActiveHoldMs"/> afterwards. USS has no idle state,
    /// so this toggles <c>.dc-scroller--active</c>; hovering is plain USS.
    /// </summary>
    internal sealed class SlimScroller
    {
        internal const string ClassName = "dc-scroller";
        internal const string ActiveClassName = "dc-scroller--active";
        internal const long ActiveHoldMs = 800;

        private readonly ScrollView scrollView;
        private readonly Scroller scroller;
        private IVisualElementScheduledItem fade;
        private bool pointerHeld;

        private SlimScroller(ScrollView scrollView)
        {
            this.scrollView = scrollView;
            scroller = scrollView.verticalScroller;
        }

        internal bool IsActive => scroller.ClassListContains(ActiveClassName);

        public static SlimScroller Attach(ScrollView scrollView)
        {
            var slim = new SlimScroller(scrollView);
            // Always shown, so the gutter it takes is always reserved and lines do not re-wrap when
            // the output first overflows. While nothing can be scrolled the thumb is hidden in USS.
            scrollView.verticalScrollerVisibility = ScrollerVisibility.AlwaysVisible;
            scrollView.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            slim.scroller.AddToClassList(ClassName);
            slim.scroller.valueChanged += slim.OnValueChanged;
            scrollView.RegisterCallback<WheelEvent>(slim.OnWheel, TrickleDown.TrickleDown);
            scrollView.RegisterCallback<PointerDownEvent>(slim.OnPointerDown, TrickleDown.TrickleDown);
            scrollView.RegisterCallback<PointerUpEvent>(slim.OnPointerUp, TrickleDown.TrickleDown);
            scrollView.RegisterCallback<PointerCancelEvent>(slim.OnPointerUp, TrickleDown.TrickleDown);
            scrollView.RegisterCallback<PointerCaptureOutEvent>(slim.OnPointerUp, TrickleDown.TrickleDown);
            return slim;
        }

        public void Detach()
        {
            scroller.valueChanged -= OnValueChanged;
            scrollView.UnregisterCallback<WheelEvent>(OnWheel, TrickleDown.TrickleDown);
            scrollView.UnregisterCallback<PointerDownEvent>(OnPointerDown, TrickleDown.TrickleDown);
            scrollView.UnregisterCallback<PointerUpEvent>(OnPointerUp, TrickleDown.TrickleDown);
            scrollView.UnregisterCallback<PointerCancelEvent>(OnPointerUp, TrickleDown.TrickleDown);
            scrollView.UnregisterCallback<PointerCaptureOutEvent>(OnPointerUp, TrickleDown.TrickleDown);
            fade?.Pause();
            scroller.RemoveFromClassList(ActiveClassName);
        }

        /// <summary>Brightens the bar and starts (or restarts) the timeout that dims it again.</summary>
        internal void Pulse()
        {
            scroller.AddToClassList(ActiveClassName);
            if (pointerHeld) return; // dims once released
            if (fade == null) fade = scroller.schedule.Execute(Dim).StartingIn(ActiveHoldMs);
            else fade.ExecuteLater(ActiveHoldMs);
        }

        private void Dim()
        {
            if (!pointerHeld) scroller.RemoveFromClassList(ActiveClassName);
        }

        private void OnWheel(WheelEvent evt)
        {
            if (evt.delta.y != 0) Pulse();
        }

        // A mouse scrolls with the bar only; touch and pen also drag the content. Other movement of
        // the scroller (the list following new lines) does not count as the user scrolling.
        private void OnPointerDown(PointerDownEvent evt)
        {
            if (evt.pointerType != PointerType.mouse || scroller.Contains(evt.target as VisualElement))
            {
                pointerHeld = true;
                fade?.Pause();
                Pulse();
            }
        }

        private void OnPointerUp(EventBase evt)
        {
            if (!pointerHeld) return;
            pointerHeld = false;
            Pulse();
        }

        private void OnValueChanged(float value)
        {
            if (pointerHeld) Pulse();
        }
    }
}
