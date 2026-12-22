using System;
using System.Collections.Generic;
using RiseOn.Core.Editor.SearchWindow;
using UnityEngine;

namespace RiseOn.Transition.Editor {
    /// <summary>
    /// Flat member choices using the Utils window, with member names kept out of folder-path parsing.
    /// </summary>
    internal sealed class MemberSearchWindow : ChoiceSearchWindow {
        private string sectionTitle;
        private Func<SearchNode> build;

        public static MemberSearchWindow OpenMembers<T>(Rect button, string title, IEnumerable<SearchChoice<T>> choices, Action<T> picked) {
#if UNITY_INCLUDE_TESTS
            if (PickerCapture<T>.Current is { } capture) {
                capture(button, title, choices, picked, null, SearchWindowMode.DropDown, null, true);
                return null;
            }
#endif
            var window = CreateInstance<MemberSearchWindow>();
            window.Prepare(title, choices);
            window.Show(button, title, node => picked(node.Data is T value ? value : default), new Vector2(250f, 360f), mode: SearchWindowMode.DropDown);
            return window;
        }

        public void PresentMembers<T>(string title, IEnumerable<SearchChoice<T>> choices, Action<T> picked) {
            Prepare(title, choices);
            ShowNext(title, node => picked(node.Data is T value ? value : default));
        }

        protected override void RegisterSections() {
            AddSection(sectionTitle, context => context.Complete(build()));
        }

        internal void Prepare<T>(string title, IEnumerable<SearchChoice<T>> choices) {
            sectionTitle = title;
            build = () => BuildTree(title, choices);
        }

        internal static SearchNode BuildTree<T>(string title, IEnumerable<SearchChoice<T>> choices) {
            var root = new SearchNode { Label = title };
            foreach (var choice in choices) {
                var node = choice.IsNone || choice.Value is null ? ConstructNoneNode(choice.Path) : new SearchNode { Label = choice.Path, Data = choice.Value, IconLoader = choice.Icon };
                node.LabelSearch = choice.LabelSearch;
                node.SecondaryLabel = choice.SecondaryLabel;
                node.BadgeLabel = choice.BadgeLabel;
                node.Tooltip = choice.Tooltip;
                node.DisabledReason = choice.DisabledReason;
                node.HasNextStep = choice.HasNextStep;
                root.AddChild(node);
            }

            return root;
        }
    }
}