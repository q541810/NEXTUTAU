using System.Collections.Generic;
using OpenUtau.App.Controls;
using OpenUtau.Core.Ustx;
using Xunit;

namespace OpenUtau.UiTest {
    public class PhonemeLookupTest {
        [Fact]
        public void NoteErrorsUseIdentityAndEveryPhoneme() {
            var first = new UNote { position = 12 };
            var sameStart = new UNote { position = 12 };
            var lookup = new PhonemeLookup(new List<UPhoneme> {
                new() { Parent = first },
                new() { Parent = sameStart },
                new() { Parent = first, Error = true },
            });
            Assert.True(lookup.HasError(first, false));
            Assert.False(lookup.HasError(sameStart, true));
            var missing = new UNote { position = 12, lyric = "a" };
            Assert.True(lookup.HasError(missing, true));
            Assert.False(lookup.HasError(missing, false));
            missing.lyric = "+";
            Assert.False(lookup.HasError(missing, true));
            missing.lyric = "-";
            Assert.False(lookup.HasError(missing, true));
        }

        [Fact]
        public void PhraseUsesLastEligiblePhonemeInListOrder() {
            var longNote = new UNote { position = 100, duration = 400 };
            var last = new UPhoneme { Parent = longNote };
            var next = new UPhoneme { Parent = new UNote { position = 500, duration = 100 } };
            var lookup = new PhonemeLookup(new List<UPhoneme> {
                new() { Parent = longNote },
                last,
                new() { Parent = new UNote { position = 120, duration = 10 } },
                new() { Parent = new UNote { position = 200, duration = 300, OverlapError = true } },
                next,
            });
            Assert.Null(lookup.LastInPhrase(0, 100));
            Assert.Same(last, lookup.LastInPhrase(130, 500));
            Assert.Same(next, lookup.LastInPhrase(500, 600));
            Assert.Null(lookup.LastInPhrase(600, 700));
        }

        [Fact]
        public void MovedNotesMayTemporarilyBeOutOfOrder() {
            var first = new UPhoneme { Parent = new UNote { position = 500, duration = 100 } };
            var second = new UPhoneme { Parent = new UNote { position = 100, duration = 100 } };
            var lookup = new PhonemeLookup(new List<UPhoneme> { first, second });
            Assert.Same(second, lookup.LastInPhrase(0, 700));
            Assert.Same(first, lookup.LastInPhrase(200, 700));
            Assert.False(lookup.HasError(first.Parent, true));
            Assert.False(lookup.HasError(second.Parent, true));
        }
    }
}
