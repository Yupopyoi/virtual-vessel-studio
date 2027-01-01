using System;
using System.Collections.Generic;
using UnityEngine.UIElements;
using VirtualVessel.UI.Binding;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Icons;
using VirtualVessel.UI.Localization;

namespace VirtualVessel.UI.Notifications
{
    /// <summary>Shows notices (components.md 3.14) at the level the user chose (UI foundation detailed design 7.8).</summary>
    public interface INotificationService
    {
        void Show(NoticeKind kind, string titleKey, string bodyKey = null);

        /// <param name="action">A button for what the user can do about it; the notice then stays until it is answered or closed.</param>
        /// <param name="always">Shows it at any level the user chose, as for the application's updates (7.8.1).</param>
        void Show(NoticeKind kind, NoticeText title, NoticeText body, NoticeAction action = null, bool always = false);

        /// <summary>Follows long work with a notice that shows a bar until the work ends (7.8.3).</summary>
        /// <param name="always">As for <c>Show</c>.</param>
        NoticeProgress BeginProgress(NoticeText title, NoticeText detail = null, bool always = false);
    }

    /// <summary>
    /// Stacks notices in a corner of the themed root. Placement and timing come from
    /// <see cref="NotificationOptions"/>; the corner is a USS class, so moving the stack needs no code
    /// change in screens. Notices that do not fit wait, highest priority first, and the stack shows how
    /// many are waiting; no notice is dropped.
    /// </summary>
    /// <remarks>Main thread only.</remarks>
    public sealed class NotificationService : INotificationService
    {
        public const string StackClass = "vv-notices";

        private readonly NotificationOptions _options;
        private readonly List<Notice> _visible = new List<Notice>();
        private readonly List<NoticeRequest> _waiting = new List<NoticeRequest>();
        private VisualElement _stack;
        private VisualElement _list;
        private WaitingCount _waitingCount;
        private long _sequence;

        public NotificationService(NotificationOptions options = null)
        {
            _options = options ?? new NotificationOptions();
        }

        public IReadOnlyList<Notice> Visible => _visible;

        public IReadOnlyList<NoticeRequest> Waiting => _waiting;

        /// <summary>Which notices show; the user's setting (UI foundation detailed design 7.8.1).</summary>
        public NoticeLevel Level
        {
            get => _options.Level;
            set => _options.Level = value;
        }

        public void Attach(VisualElement root)
        {
            if (root == null)
            {
                throw new ArgumentNullException(nameof(root));
            }

            _stack?.RemoveFromHierarchy();
            _stack = new VisualElement { pickingMode = PickingMode.Ignore };
            _stack.AddToClassList(StackClass);
            _stack.AddToClassList(NotificationPolicy.CornerClass(_options.Corner));
            _list = new VisualElement { pickingMode = PickingMode.Ignore };
            _waitingCount = new WaitingCount();
            _stack.Add(_list);

            // The waiting count sits nearest the corner, after the newest notice.
            _stack.Insert(NotificationPolicy.NewestFirst(_options.Corner) ? 0 : 1, _waitingCount);
            root.Add(_stack);
        }

        public void Show(NoticeKind kind, string titleKey, string bodyKey = null)
        {
            Show(kind, NoticeText.Of(titleKey), NoticeText.Of(bodyKey));
        }

        public void Show(NoticeKind kind, NoticeText title, NoticeText body, NoticeAction action = null, bool always = false)
        {
            if (always || NotificationPolicy.Shows(kind, _options.Level))
            {
                Enqueue(new NoticeRequest(kind, title, body, _sequence++, null, action));
            }
        }

        public NoticeProgress BeginProgress(NoticeText title, NoticeText detail = null, bool always = false)
        {
            var progress = new NoticeProgress(EndProgress);
            progress.Report(null, detail);

            // Progress is information: hidden below the "All" level, while its result may still show.
            if (always || NotificationPolicy.Shows(NoticeKind.Info, _options.Level))
            {
                Enqueue(new NoticeRequest(NoticeKind.Info, title, null, _sequence++, progress));
            }

            return progress;
        }

        private void Enqueue(NoticeRequest request)
        {
            if (_stack == null)
            {
                throw new InvalidOperationException("The notification service is not attached to a root.");
            }

            if (!NotificationPolicy.HasRoom(_visible.Count, _options.MaxVisible))
            {
                int makeRoom = NotificationPolicy.ToMakeRoomFor(Requests(_visible), request);
                if (makeRoom < 0)
                {
                    _waiting.Add(request);
                    _waitingCount.Count = _waiting.Count;
                    return;
                }

                // Sent back, not dropped: it is shown again when its turn comes.
                Notice displaced = _visible[makeRoom];
                Remove(displaced, showNext: false);
                _waiting.Add(displaced.Request);
            }

            Display(request);
            _waitingCount.Count = _waiting.Count;
        }

        /// <summary>The failure text from a command (<c>UiServices.ShowFailure</c>) as an error notice.</summary>
        public void ShowFailure(string messageKey)
        {
            Show(NoticeKind.Error, CommonStrings.FailureTitle, messageKey);
        }

        // The progress notice gives way to the result; with no result, the next waiting notice takes its place.
        private void EndProgress(NoticeProgress progress, NoticeKind? kind, NoticeText title, NoticeText body)
        {
            _waiting.RemoveAll(request => request.Progress == progress);
            Notice shown = _visible.Find(notice => notice.Request.Progress == progress);
            if (shown != null)
            {
                Remove(shown, showNext: false);
            }

            if (kind.HasValue)
            {
                Show(kind.Value, title, body);
            }

            if (_stack != null)
            {
                ShowWaiting();
            }
        }

        private static List<NoticeRequest> Requests(List<Notice> notices)
        {
            var requests = new List<NoticeRequest>(notices.Count);
            foreach (Notice notice in notices)
            {
                requests.Add(notice.Request);
            }

            return requests;
        }

        private void Display(NoticeRequest request)
        {
            var notice = new Notice(request);
            notice.Closed += () => Remove(notice, showNext: true);
            _visible.Add(notice);
            if (NotificationPolicy.NewestFirst(_options.Corner))
            {
                _list.Insert(0, notice);
            }
            else
            {
                _list.Add(notice);
            }

            _stack.BringToFront();
            notice.style.transitionDuration = new List<TimeValue> { new TimeValue(TransitionMilliseconds(notice), TimeUnit.Millisecond) };

            // The entering style must be applied once before it is removed, or there is nothing to animate from.
            EventCallback<GeometryChangedEvent> onFirstLayout = null;
            onFirstLayout = _ =>
            {
                notice.UnregisterCallback(onFirstLayout);
                notice.RemoveFromClassList(Notice.EnteringClass);
            };
            notice.RegisterCallback(onFirstLayout);
            StartTimer(notice, NotificationPolicy.AutoHideAfter(request, _options));
        }

        private void StartTimer(Notice notice, TimeSpan? duration)
        {
            if (duration == null)
            {
                return;
            }

            long ms = (long)duration.Value.TotalMilliseconds;
            IVisualElementScheduledItem timer = notice.schedule.Execute(() => Remove(notice, showNext: true)).StartingIn(ms);
            if (_options.PauseOnHover)
            {
                notice.RegisterCallback<PointerEnterEvent>(_ => timer.Pause());
                notice.RegisterCallback<PointerLeaveEvent>(_ => timer.ExecuteLater(ms));
            }
        }

        private void Remove(Notice notice, bool showNext)
        {
            if (!_visible.Remove(notice))
            {
                return;
            }

            long delay = TransitionMilliseconds(notice);
            if (delay == 0)
            {
                notice.RemoveFromHierarchy();
            }
            else
            {
                notice.AddToClassList(Notice.LeavingClass);
                notice.schedule.Execute(notice.RemoveFromHierarchy).StartingIn(delay);
            }

            if (showNext)
            {
                ShowWaiting();
            }
        }

        private void ShowWaiting()
        {
            while (_waiting.Count > 0 && NotificationPolicy.HasRoom(_visible.Count, _options.MaxVisible))
            {
                int next = NotificationPolicy.NextToShow(_waiting);
                NoticeRequest request = _waiting[next];
                _waiting.RemoveAt(next);
                Display(request);
            }

            _waitingCount.Count = _waiting.Count;
        }

        /// <summary>The transition length is set from the options here, so USS does not repeat the number.</summary>
        private long TransitionMilliseconds(VisualElement notice)
        {
            return ReducedMotion.IsOn(notice) ? 0 : (long)_options.TransitionDuration.TotalMilliseconds;
        }
    }

    /// <summary>
    /// One notice: a status shape, a bold title, a body that says what to do next, and Close. A notice that
    /// follows work shows its detail as the body and a bar under it while the fraction is known.
    /// </summary>
    public sealed class Notice : VisualElement
    {
        public const string UssClass = "vv-notice";

        public const string EnteringClass = UssClass + "--entering";

        public const string LeavingClass = UssClass + "--leaving";

        private ILocalizer _localizer;

        public Notice(NoticeRequest request)
        {
            Request = request;
            AddToClassList(UssClass);
            AddToClassList(UssClass + "--" + request.Kind.ToString().ToLowerInvariant());
            AddToClassList(EnteringClass);

            var icon = new Icon(NotificationPolicy.IconFor(request.Kind));
            icon.AddToClassList(UssClass + "__icon");
            Add(icon);

            var text = new VisualElement();
            text.AddToClassList(UssClass + "__text");
            Title = QuietText.Of(new Label());
            Title.AddToClassList(UssClass + "__title");
            Title.AddToClassList("vv-bold");
            Body = QuietText.Of(new Label());
            Body.AddToClassList(UssClass + "__body");
            Body.AddToClassList("vv-text-caption");
            text.Add(Title);
            text.Add(Body);
            if (request.Progress != null)
            {
                Meter = new ProgressMeter();
                Meter.AddToClassList(UssClass + "__progress");
                text.Add(Meter);
            }

            if (request.Action != null)
            {
                ActionButton = Ui.Button(request.Action.TextKey);
                ActionButton.AddToClassList(UssClass + "__action");
                ActionButton.clicked += () =>
                {
                    Closed?.Invoke();
                    request.Action.Run();
                };
                text.Add(ActionButton);
            }

            Add(text);
            PanelLifetime.WhileAttached(this, services =>
            {
                _localizer = services?.Localizer;
                Refresh();
                Action<LocaleInfo> onLocale = _ => Refresh();
                if (_localizer != null)
                {
                    _localizer.LocaleChanged += onLocale;
                }

                NoticeProgress progress = request.Progress;
                if (progress != null)
                {
                    progress.Changed += Refresh;
                }

                ILocalizer localizer = _localizer;
                return new DisposeAction(() =>
                {
                    if (localizer != null)
                    {
                        localizer.LocaleChanged -= onLocale;
                    }

                    if (progress != null)
                    {
                        progress.Changed -= Refresh;
                    }

                    _localizer = null;
                });
            });

            CloseButton = new IconButton(IconName.Close) { TooltipKey = CommonStrings.Close };
            CloseButton.AddToClassList(UssClass + "__close");
            CloseButton.clicked += () => Closed?.Invoke();
            Add(CloseButton);
        }

        public event Action Closed;

        public NoticeRequest Request { get; }

        /// <summary>The bar of a notice that follows work; null for others.</summary>
        public ProgressMeter Meter { get; }

        /// <summary>The button for what the user can do about it; null without one.</summary>
        public ActionButton ActionButton { get; }

        public NoticeKind Kind => Request.Kind;

        public Label Title { get; }

        public Label Body { get; }

        public IconButton CloseButton { get; }

        private void Refresh()
        {
            NoticeProgress progress = Request.Progress;
            Title.text = NoticeText.Resolve(_localizer, Request.Title);
            string body = NoticeText.Resolve(_localizer, progress != null ? progress.Detail ?? Request.Body : Request.Body);
            Body.text = body;
            Body.style.display = string.IsNullOrEmpty(body) ? DisplayStyle.None : DisplayStyle.Flex;
            if (Meter != null)
            {
                Meter.style.display = progress.Fraction.HasValue ? DisplayStyle.Flex : DisplayStyle.None;
                Meter.Progress = progress.Fraction ?? 0f;
            }
        }
    }

    /// <summary>"N more" at the corner end of the stack, so that waiting notices are not hidden. Hidden at zero.</summary>
    public sealed class WaitingCount : VisualElement
    {
        public const string UssClass = "vv-notices__waiting";

        private readonly Label _label;
        private ILocalizer _localizer;
        private int _count;

        public WaitingCount()
        {
            pickingMode = PickingMode.Ignore;
            AddToClassList(UssClass);
            Add(new Icon(IconName.Plus) { pickingMode = PickingMode.Ignore });
            _label = QuietText.Of(new Label { pickingMode = PickingMode.Ignore });
            _label.AddToClassList("vv-text-caption");
            _label.AddToClassList("vv-bold");
            Add(_label);
            Refresh();
            PanelLifetime.WhileAttached(this, services =>
            {
                ILocalizer localizer = services?.Localizer;
                _localizer = localizer;
                Refresh();
                if (localizer == null)
                {
                    return DisposeAction.None;
                }

                Action<LocaleInfo> onChanged = _ => Refresh();
                localizer.LocaleChanged += onChanged;
                return new DisposeAction(() =>
                {
                    localizer.LocaleChanged -= onChanged;
                    _localizer = null;
                });
            });
        }

        public int Count
        {
            get => _count;
            set
            {
                _count = value;
                Refresh();
            }
        }

        public string Text => _label.text;

        /// <summary>The text for <paramref name="count"/> waiting notices; empty for none. Pure.</summary>
        public static string Format(ILocalizer localizer, int count)
        {
            if (count <= 0)
            {
                return string.Empty;
            }

            return localizer != null ? localizer.Plural(CommonStrings.MoreNotices, count) : "[" + CommonStrings.MoreNotices + "]";
        }

        private void Refresh()
        {
            _label.text = Format(_localizer, _count);
            style.display = _count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
