using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UIElements;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Localization;

namespace VirtualVessel.UI.Dialogs
{
    public enum ConfirmStyle
    {
        Normal,

        /// <summary>For operations that are hard to undo: the confirm button is Danger and Cancel gets focus.</summary>
        Danger,

        /// <summary>
        /// For showing something to read, such as a registered avatar's terms of use: no Cancel, and the confirm
        /// button closes it, as Esc does.
        /// </summary>
        Information,
    }

    /// <summary>Asks the user to confirm an operation (components.md 3.11, UI foundation detailed design 6.4).</summary>
    public interface IDialogService
    {
        /// <summary>Returns true when the user confirms; false for Cancel, Esc, or a canceled token.</summary>
        /// <param name="details">Read-only content under the body, such as a model's terms of use; null for none.</param>
        /// <param name="bodyArgs">Values for the body's placeholders, such as {count}; null for none.</param>
        Task<bool> ConfirmAsync(string titleKey, string bodyKey, string confirmKey, ConfirmStyle style = ConfirmStyle.Normal, CancellationToken cancellationToken = default, VisualElement details = null, (string Name, object Value)[] bodyArgs = null);

        /// <summary>Asks for a secret in a masked field. Returns what was entered, or null for Cancel, Esc, or a canceled token.</summary>
        Task<string> AskSecretAsync(string titleKey, string bodyKey, string fieldKey, string confirmKey, CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// A modal confirmation dialog. While it is open, a scrim blocks the screen behind it, Tab moves only
    /// between its buttons, and Esc cancels. Focus returns to where it was when it closes. Requests made
    /// while a dialog is open wait their turn.
    /// </summary>
    public sealed class DialogService : IDialogService
    {
        public const string OverlayClass = "vv-dialog-overlay";

        private readonly SemaphoreSlim _turn = new SemaphoreSlim(1, 1);
        private VisualElement _root;

        public bool IsOpen => Current != null;

        /// <summary>The dialog on screen, or null.</summary>
        public ConfirmDialog Current { get; private set; }

        /// <summary>Which button gets focus first. Pure.</summary>
        public static bool FocusCancelFirst(ConfirmStyle style)
        {
            return style == ConfirmStyle.Danger;
        }

        public void Attach(VisualElement root)
        {
            _root = root ?? throw new ArgumentNullException(nameof(root));
        }

        public async Task<string> AskSecretAsync(string titleKey, string bodyKey, string fieldKey, string confirmKey, CancellationToken cancellationToken = default)
        {
            TextInput field = Ui.TextField(fieldKey);
            field.Masked = true;
            bool confirmed = await AskAsync(titleKey, bodyKey, confirmKey, ConfirmStyle.Normal, field, field, cancellationToken);
            string entered = confirmed ? field.value : null;

            // The field has left the screen; what was typed does not stay in it.
            field.SetValueWithoutNotify(string.Empty);
            return entered;
        }

        public Task<bool> ConfirmAsync(string titleKey, string bodyKey, string confirmKey, ConfirmStyle style = ConfirmStyle.Normal, CancellationToken cancellationToken = default, VisualElement details = null, (string Name, object Value)[] bodyArgs = null)
        {
            return AskAsync(titleKey, bodyKey, confirmKey, style, details, null, cancellationToken, bodyArgs);
        }

        private async Task<bool> AskAsync(string titleKey, string bodyKey, string confirmKey, ConfirmStyle style, VisualElement details, TextInput input, CancellationToken cancellationToken, (string Name, object Value)[] bodyArgs = null)
        {
            if (_root == null)
            {
                throw new InvalidOperationException("The dialog service is not attached to a root.");
            }

            await _turn.WaitAsync(cancellationToken);
            try
            {
                return await ShowAsync(titleKey, bodyKey, confirmKey, style, details, input, cancellationToken, bodyArgs);
            }
            finally
            {
                _turn.Release();
            }
        }

        private async Task<bool> ShowAsync(string titleKey, string bodyKey, string confirmKey, ConfirmStyle style, VisualElement details, TextInput input, CancellationToken cancellationToken, (string Name, object Value)[] bodyArgs)
        {
            var result = new TaskCompletionSource<bool>();
            Focusable previousFocus = _root.focusController?.focusedElement;
            var overlay = new VisualElement();
            overlay.AddToClassList(OverlayClass);
            var dialog = new ConfirmDialog(titleKey, bodyKey, confirmKey, style, details, bodyArgs);
            overlay.Add(dialog);

            dialog.Confirm.clicked += () => result.TrySetResult(true);
            dialog.Cancel.clicked += () => result.TrySetResult(false);
            EventCallback<KeyDownEvent> onKey = evt =>
            {
                if (evt.keyCode == KeyCode.Escape)
                {
                    result.TrySetResult(false);
                    evt.StopPropagation();
                }
            };
            EventCallback<NavigationCancelEvent> onCancel = evt =>
            {
                result.TrySetResult(false);
                evt.StopPropagation();
            };
            EventCallback<NavigationMoveEvent> onMove = evt => TrapFocus(evt, dialog, input);
            _root.RegisterCallback(onKey, TrickleDown.TrickleDown);
            _root.RegisterCallback(onCancel, TrickleDown.TrickleDown);
            _root.RegisterCallback(onMove, TrickleDown.TrickleDown);

            using (cancellationToken.Register(() => result.TrySetResult(false)))
            {
                _root.Add(overlay);
                Current = dialog;
                overlay.schedule.Execute(() =>
                {
                    if (input != null)
                    {
                        input.FocusInput();
                    }
                    else
                    {
                        (FocusCancelFirst(style) ? dialog.Cancel : dialog.Confirm).Focus();
                    }
                });
                try
                {
                    return await result.Task;
                }
                finally
                {
                    _root.UnregisterCallback(onKey, TrickleDown.TrickleDown);
                    _root.UnregisterCallback(onCancel, TrickleDown.TrickleDown);
                    _root.UnregisterCallback(onMove, TrickleDown.TrickleDown);
                    overlay.RemoveFromHierarchy();
                    Current = null;
                    (previousFocus as VisualElement)?.Focus();
                }
            }
        }

        /// <summary>Keeps Tab and Shift+Tab inside the dialog: its buttons, and its field when it has one.</summary>
        private void TrapFocus(NavigationMoveEvent evt, ConfirmDialog dialog, TextInput input)
        {
            if (evt.direction != NavigationMoveEvent.Direction.Next && evt.direction != NavigationMoveEvent.Direction.Previous
                && evt.direction != NavigationMoveEvent.Direction.Left && evt.direction != NavigationMoveEvent.Direction.Right)
            {
                return;
            }

            Focusable focused = dialog.Confirm.focusController?.focusedElement;
            bool forward = evt.direction == NavigationMoveEvent.Direction.Next || evt.direction == NavigationMoveEvent.Direction.Right;
            if (!dialog.CancelShown)
            {
                dialog.Confirm.Focus();
            }
            else if (input == null)
            {
                (focused == dialog.Confirm ? dialog.Cancel : dialog.Confirm).Focus();
            }
            else if (focused == dialog.Confirm)
            {
                if (forward)
                {
                    input.FocusInput();
                }
                else
                {
                    dialog.Cancel.Focus();
                }
            }
            else if (focused == dialog.Cancel)
            {
                if (forward)
                {
                    dialog.Confirm.Focus();
                }
                else
                {
                    input.FocusInput();
                }
            }
            else
            {
                (forward ? dialog.Cancel : dialog.Confirm).Focus();
            }

            evt.StopPropagation();
            _root.focusController?.IgnoreEvent(evt);
        }
    }

    /// <summary>The confirmation dialog: title, what will happen, Cancel, and the confirm button; for information, the confirm button alone.</summary>
    public sealed class ConfirmDialog : VisualElement
    {
        public const string UssClass = "vv-dialog";

        public const string DetailsClass = UssClass + "__details";

        /// <param name="details">Read-only content under the body; focus stays on the buttons.</param>
        public ConfirmDialog(string titleKey, string bodyKey, string confirmKey, ConfirmStyle style, VisualElement details = null, (string Name, object Value)[] bodyArgs = null)
        {
            AddToClassList(UssClass);
            var title = new Label();
            title.AddToClassList(UssClass + "__title");
            title.AddToClassList("vv-bold");
            var body = new Label();
            body.AddToClassList(UssClass + "__body");
            body.AddToClassList("vv-text-body");
            new KeyedText(title, text => title.text = text) { Key = titleKey };
            new KeyedText(body, text => body.text = text) { Key = bodyKey, Args = bodyArgs };
            Add(title);
            Add(body);
            if (details != null)
            {
                details.AddToClassList(DetailsClass);
                Add(details);
            }

            var buttons = new VisualElement();
            buttons.AddToClassList(UssClass + "__buttons");
            Cancel = new ActionButton(CommonStrings.Cancel, ButtonVariant.Secondary);
            Confirm = new ActionButton(confirmKey, style == ConfirmStyle.Danger ? ButtonVariant.Danger : ButtonVariant.Primary);
            buttons.Add(Cancel);
            buttons.Add(Confirm);
            Add(buttons);
            CancelShown = style != ConfirmStyle.Information;
            Cancel.style.display = CancelShown ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <summary>Whether Cancel is offered: not when the dialog only shows something.</summary>
        public bool CancelShown { get; }

        public ActionButton Cancel { get; }

        public ActionButton Confirm { get; }
    }
}
