using UnityEngine.UIElements;

namespace VirtualVessel.UI.Controls
{
    /// <summary>
    /// The project's text elements. Text elements send a <c>ChangeEvent&lt;string&gt;</c> when their text
    /// changes, and it bubbles. In a component whose own value is a string, that would look like a value change
    /// to its listeners, so the inner labels keep those events to themselves. Wrapped text also keeps from
    /// leaving a character alone on its last line (<see cref="LineBalance"/>).
    /// </summary>
    internal static class QuietText
    {
        /// <param name="balanced">False for text whose width its owner sets, as the tooltip's.</param>
        public static T Of<T>(T element, bool balanced = true)
            where T : TextElement
        {
            element.RegisterCallback<ChangeEvent<string>>(evt => evt.StopPropagation());
            if (balanced)
            {
                LineBalance.Attach(element);
            }

            return element;
        }
    }
}
