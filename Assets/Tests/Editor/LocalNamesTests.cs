using NUnit.Framework;
using UnityEngine;

namespace DoA.Tests
{
    // Playtest, 2026-12-19: local players spell a short name so the scoreboard tells them apart
    public class LocalNamesTests
    {
        [SetUp]
        public void NoneSaved()
        {
            LocalNames.UseNoneSaved();
        }

        [TearDown]
        public void Forget()
        {
            LocalNames.UseNoneSaved();
        }

        [Test]
        public void Clean_UpperCase_LettersAndDigits_FiveAtMost()
        {
            Assert.AreEqual("RYANX", LocalNames.Clean("  ryan!x "));
            Assert.AreEqual("ABCDE", LocalNames.Clean("abcdefg"));
            Assert.AreEqual("", LocalNames.Clean("   "));
            Assert.AreEqual("", LocalNames.Clean(null));
            Assert.AreEqual("BA", LocalNames.Clean("<b>a"), "no markup reaches the board");
            Assert.AreEqual("A B", LocalNames.Clean("a b"), "a space inside stays");
            Assert.AreEqual("ÉMILE", LocalNames.Clean("émile"), "a keyboard can type accents");
        }

        [Test]
        public void Step_Wraps_RoundTheLetters()
        {
            Assert.AreEqual('B', LocalNames.Step('A', 1));
            Assert.AreEqual('0', LocalNames.Step('Z', 1));
            Assert.AreEqual('9', LocalNames.Step(' ', -1));
            Assert.AreEqual(' ', LocalNames.Step('9', 1));
            Assert.AreEqual('A', LocalNames.Step('é', 1), "a letter a pad can't spell steps to A");
        }

        [Test]
        public void Parse_KeepsWhatItCanRead()
        {
            LocalNames.Parse("seat2=bob\nbad line\nseat9=X\nseat1=  \nseat3=<i>zed");
            Assert.AreEqual("BOB", LocalNames.Get(1));
            Assert.AreEqual("", LocalNames.Get(0));
            Assert.AreEqual("IZED", LocalNames.Get(2));
            Assert.AreEqual("", LocalNames.Get(3));
            Assert.AreEqual("", LocalNames.Get(7), "no such player");
        }

        [Test]
        public void ToText_RoundTrips()
        {
            LocalNames.Parse("seat1=RYAN\nseat4=KAT");
            string text = LocalNames.ToText();
            LocalNames.UseNoneSaved();
            LocalNames.Parse(text);
            Assert.AreEqual("RYAN", LocalNames.Get(0));
            Assert.AreEqual("KAT", LocalNames.Get(3));
        }

        static NameRow Row(int seat)
        {
            GameObject sliders = new GameObject("Sliders", typeof(RectTransform));
            return NameRow.Build(sliders.transform, null, () => seat);
        }

        static void Gone(NameRow row)
        {
            Object.DestroyImmediate(row.transform.parent.gameObject);
        }

        [Test]
        public void NameRow_OnAPad_StepsLettersAndKeepsTheName()
        {
            NameRow row = Row(1);
            try
            {
                Assert.AreEqual("", row.Shown);
                row.Begin();
                Assert.IsTrue(row.Editing);
                row.Change(1);
                row.Change(1);
                row.Move(1);
                row.Change(-1); // a space goes back to 9
                row.Finish();
                Assert.IsFalse(row.Editing);
                Assert.AreEqual("B9", LocalNames.Get(1));
                Assert.AreEqual("", LocalNames.Get(0), "only that player's");

                row.Begin();
                row.Move(9);
                Assert.AreEqual(LocalNames.MAX - 1, row.Cursor, "the underline stays on the row");
                row.Finish();
            }
            finally { Gone(row); }
        }

        [Test]
        public void NameRow_Typed_AddsDeletesAndStopsAtFive()
        {
            NameRow row = Row(0);
            try
            {
                row.Begin();
                row.Type('r');
                row.Type('y');
                row.Delete();
                Assert.AreEqual("R", row.Shown);
                foreach (char c in "abcdefg")
                    row.Type(c);
                Assert.AreEqual("RABCD", row.Shown);
                row.Type('!'); // not a letter: nothing
                row.Finish();
                Assert.AreEqual("RABCD", LocalNames.Get(0));
            }
            finally { Gone(row); }
        }

        [Test]
        public void NameRow_OnlySpaces_IsNoName()
        {
            LocalNames.Set(2, "ZED");
            NameRow row = Row(2);
            try
            {
                row.Begin();
                for (int i = 0; i < 3; i++) { row.Delete(); }
                row.Finish();
                Assert.AreEqual("", LocalNames.Get(2));
            }
            finally { Gone(row); }
        }

        [Test]
        public void StartingColour_EachPlayerNumberDiffers()
        {
            int[] picks = new int[4];
            for (int seat = 0; seat < 4; seat++)
                picks[seat] = CustomizationSelector.StartingColour(seat, 6);
            CollectionAssert.AreEqual(new[] { 0, 1, 2, 4 }, picks, "purple, red, green, blue");
            CollectionAssert.AllItemsAreUnique(picks);
            Assert.Less(CustomizationSelector.StartingColour(3, 3), 3, "fewer colours: still one there is");
        }

        [Test]
        public void Scoreboard_CompactName_IsShortForAStandIn()
        {
            Assert.AreEqual("P2", Scoreboard.CompactName(PlayerNames.Fallback(1), 1));
            Assert.AreEqual("RYAN", Scoreboard.CompactName("RYAN", 0));
        }

        [Test]
        public void Short_IsPAndTheNumber()
        {
            Assert.AreEqual("P1", LocalNames.Short(0));
            Assert.AreEqual("P4", LocalNames.Short(3));
        }
    }
}
