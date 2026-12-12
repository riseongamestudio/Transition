using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace RiseOn.Transitions.Tests {
    // Run with a graphics device on the hidden desktop: these checks use the real popup and panel.
    [EditorResources]
    public sealed class MemberPickerLayoutTests {
        private class Holder {
            internal const string LongMemberName = nameof(ExtremelyLongMemberNameThatMustEllipsizeWhileItsTypeAndAccessBadgeStayVisibleWithAdditionalDiagnosticContextAndAdditionalDiagnosticContextAndAdditionalDiagnosticContextAndAdditionalDiagnosticContextAndAdditionalDiagnosticContextAndAdditionalDiagnosticContextAndAdditionalDiagnosticContextAndAdditionalDiagnosticContext);
            [TransitionMember] private float ExtremelyLongMemberNameThatMustEllipsizeWhileItsTypeAndAccessBadgeStayVisibleWithAdditionalDiagnosticContextAndAdditionalDiagnosticContextAndAdditionalDiagnosticContextAndAdditionalDiagnosticContextAndAdditionalDiagnosticContextAndAdditionalDiagnosticContextAndAdditionalDiagnosticContextAndAdditionalDiagnosticContext { get; set; }
            [TransitionMember] internal float Short { get; set; }
            public float Public { get; set; }
            [TransitionMember] protected internal float CombinedField;
            [TransitionMember] private protected float CombinedProperty { get; set; }
        }

        private Editor.MemberSearchWindow window;
        private EditorWindow listWindow;
        private static int anchorIndex;
        private const string RowClass = "search-window__row";

        [TearDown] public void Close() {
            if (window) window.Close();
        }

        [UnityTest] public IEnumerator LongRealMemberEllipsizesAndKeepsMetadata() {
            foreach (var (width, search) in new[] { (320, false), (320, true), (700, false), (700, true) }) {
                yield return Open(width);
                if (search) window.rootVisualElement.Q<TextField>().value = "ExtremelyLong";
                yield return Render();
                var row = Rows().Single(item => ((Label)item[1]).text.Contains("ExtremelyLong"));
                var name = (Label)row[1];
                var type = (Label)row[2];
                var badge = (Label)row[3];
                Assert.That(name.resolvedStyle.textOverflow, Is.EqualTo(TextOverflow.Ellipsis));
                Assert.That(name.isElided, Is.True);
                Assert.That(type.text, Is.EqualTo("float"));
                Assert.That(badge.text, Is.EqualTo("private"));
                foreach (var label in new[] { type, badge }) {
                    Assert.That(label.enableRichText, Is.False);
                    Assert.That(label.isElided, Is.False);
                    Assert.That(label.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
                    Assert.That(label.resolvedStyle.visibility, Is.EqualTo(Visibility.Visible));
                    Assert.That(label.worldBound.width, Is.GreaterThan(20));
                    Assert.That(label.worldBound.xMin, Is.GreaterThanOrEqualTo(name.worldBound.xMax - 1));
                    Assert.That(label.worldBound.xMax, Is.LessThanOrEqualTo(row.worldBound.xMax + 1));
                }
                foreach (var other in Rows()) {
                    Assert.That(other[2].worldBound.x, Is.EqualTo(type.worldBound.x).Within(1));
                    Assert.That(other[3].worldBound.x, Is.EqualTo(badge.worldBound.x).Within(1));
                }
                var fullName = typeof(Holder).FullName + "." + Holder.LongMemberName;
                Assert.That(row.tooltip, Is.EqualTo(fullName + "\nfloat\nprivate"));
                Assert.That(name.text, Does.Not.Contain("private").And.Not.Contain("float"));
                Close();
                yield return Render();
            }
        }

        [UnityTest] public IEnumerator RealMemberMetadataIsSearchable() {
            foreach (var query in new[] { "float", "private", "internal", "protected internal", "private protected" }) {
                yield return Open(320);
                window.rootVisualElement.Q<TextField>().value = query;
                yield return Render();
                Assert.That(Rows().Any(row => ((Label)row[2]).text == query || ((Label)row[3]).text == query), Is.True, "The metadata match must be present; fuzzy name matches may also be returned.");
                Close();
                yield return Render();
            }
        }

        [UnityTest] public IEnumerator PointerHoverAndKeyboardSelectionUseDifferentColors() {
            yield return Open(320);
            var row = Rows().Single(item => ((Label)item[3]).text is "internal");
            using (var evt = PointerMoveEvent.GetPooled(new Event { type = EventType.MouseMove, mousePosition = row.worldBound.center })) {
                evt.target = row;
                row.SendEvent(evt);
            }
            yield return Render();
            row = Rows().Single(item => ((Label)item[3]).text is "internal");
            Assert.That(row.ClassListContains("search-window__row--hovered"), Is.True);
            Assert.That(row.ClassListContains("search-window__row--selected"), Is.False);
            Assert.That(((Label)row[2]).text, Is.EqualTo("float"));
            Assert.That(((Label)row[3]).text, Is.EqualTo("internal"));
            var hover = row.resolvedStyle.backgroundColor;
            window.SendEvent(new Event { type = EventType.KeyDown, keyCode = KeyCode.DownArrow });
            yield return Render();
            var selected = Rows().Single(item => item.ClassListContains("search-window__row--selected"));
            Assert.That(selected.ClassListContains("search-window__row--hovered"), Is.False);
            Assert.That(selected.resolvedStyle.backgroundColor, Is.Not.EqualTo(hover));
        }

        private IEnumerator Open(int width) {
            var existing = Resources.FindObjectsOfTypeAll<EditorWindow>();
            window = Editor.MemberSearchWindow.OpenMembers(new Rect(40 + 8 * anchorIndex++, 80, width, 20), "Members", Editor.NodeUtils.ListChoices(typeof(Holder), true), (Editor.NodeUtils.Pick _) => { });
            yield return Render();
            listWindow = Resources.FindObjectsOfTypeAll<EditorWindow>().Except(existing).Single(item => item != window && item.rootVisualElement.Q(className: "search-window__content") is not null);
            Assert.That((bool)listWindow, Is.True);
            window.position = new Rect(40, 100, width, window.position.height);
            listWindow.position = new Rect(40, 150, width, 180);
            listWindow.rootVisualElement.style.width = width;
            listWindow.rootVisualElement.style.height = 180;
            listWindow.rootVisualElement.Q(className: "search-window__content").style.height = 180;
            yield return Render();
        }

        private IEnumerator Render() {
            for (var frame = 0; frame is < 8; frame++) {
                if (window) window.Repaint();
                if (listWindow) listWindow.Repaint();
                yield return null;
            }
        }

        private VisualElement[] Rows() {
            return listWindow.rootVisualElement.Query<VisualElement>(className: RowClass).ToList().OrderBy(row => (int)row.userData).ToArray();
        }
    }
}