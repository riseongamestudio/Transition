using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace RiseOn.Transition.Tests {
    // One native host renders the actual production visual tree; native dropdown geometry remains a separate risk.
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
        private SinglePickerPanel panel;
        private const string RowClass = "search-window__row";

        [TearDown] public void Close() {
            panel?.Dispose(); panel = null;
        }

        [UnityTest] public IEnumerator LongRealMemberEllipsizesAndKeepsMetadata() {
            yield return Open(320);
            var originalWindow = window;
            var originalList = listWindow;
            foreach (var (width, search) in new[] { (320, false), (320, true), (700, false), (700, true) }) {
                Resize(width);
                window.rootVisualElement.Q<TextField>().value = search ? "ExtremelyLong" : string.Empty;
                yield return Render();
                Assert.That(window, Is.SameAs(originalWindow));
                Assert.That(listWindow, Is.SameAs(originalList));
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
            }
        }

        [UnityTest] public IEnumerator RealMemberMetadataIsSearchable() {
            yield return Open(320);
            var originalWindow = window;
            var originalList = listWindow;
            foreach (var query in new[] { "float", "private", "internal", "protected internal", "private protected" }) {
                window.rootVisualElement.Q<TextField>().value = query;
                yield return Render();
                Assert.That(window, Is.SameAs(originalWindow));
                Assert.That(listWindow, Is.SameAs(originalList));
                Assert.That(Rows().Any(row => ((Label)row[2]).text == query || ((Label)row[3]).text == query), Is.True, "The metadata match must be present; fuzzy name matches may also be returned.");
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
            using (var key = KeyDownEvent.GetPooled(new Event { type = EventType.KeyDown, keyCode = KeyCode.DownArrow })) window.rootVisualElement.SendEvent(key);
            yield return Render();
            var selected = Rows().Single(item => item.ClassListContains("search-window__row--selected"));
            Assert.That(selected.ClassListContains("search-window__row--hovered"), Is.False);
            Assert.That(selected.resolvedStyle.backgroundColor, Is.Not.EqualTo(hover));
        }

        private IEnumerator Open(int width) {
            panel = SinglePickerPanel.Members(width, Editor.NodeUtils.ListChoices(typeof(Holder), true));
            window = (Editor.MemberSearchWindow)panel.Controller;
            listWindow = panel.Host;
            yield return Render();
            panel.AssertOwned();
            Resize(width);
            yield return Render();
        }

        private void Resize(int width) {
            listWindow.position = new Rect(40, 100, width, 260);
            listWindow.rootVisualElement.style.width = width;
            listWindow.rootVisualElement.style.height = 260;
            listWindow.rootVisualElement.Q(className: "search-window__content").style.height = 180;
        }

        private IEnumerator Render() {
            for (var frame = 0; frame is < 8; frame++) {
                panel.AssertOwned();
                if (listWindow) listWindow.Repaint();
                yield return null;
            }
        }

        private VisualElement[] Rows() {
            return listWindow.rootVisualElement.Query<VisualElement>(className: RowClass).ToList().OrderBy(row => (int)row.userData).ToArray();
        }
    }
}