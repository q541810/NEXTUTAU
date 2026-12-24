using System.Collections.Generic;
using OpenUtau.Core.Ustx;

namespace OpenUtau.App.Controls {
    /// <summary>
    /// Searches a part's phonemes by the position of the parent note. Check ordering once
    /// per draw because a drag can move notes before the phonemizer replaces its old list.
    /// </summary>
    public readonly struct PhonemeLookup {
        readonly List<UPhoneme>? phonemes;
        readonly bool ordered;

        public PhonemeLookup(List<UPhoneme>? phonemes) {
            this.phonemes = phonemes;
            if (phonemes == null) {
                return;
            }
            ordered = true;
            int previous = int.MinValue;
            foreach (var ph in phonemes) {
                if (ph.Parent == null || ph.Parent.position < previous) {
                    ordered = false;
                    break;
                }
                previous = ph.Parent.position;
            }
        }

        static int FirstAtOrAfter(List<UPhoneme> phonemes, int tick) {
            int lo = 0, hi = phonemes.Count;
            while (lo < hi) {
                int mid = lo + (hi - lo) / 2;
                if (phonemes[mid].Parent.position < tick) {
                    lo = mid + 1;
                } else {
                    hi = mid;
                }
            }
            return lo;
        }

        // A note without phonemes is an error only after phonemization, except for continuations.
        public bool HasError(UNote note, bool upToDate) {
            if (note.Error || phonemes == null) {
                return note.Error;
            }
            bool found = false;
            for (int i = ordered ? FirstAtOrAfter(phonemes, note.position) : 0; i < phonemes.Count; ++i) {
                var ph = phonemes[i];
                if (ordered && ph.Parent.position != note.position) {
                    break;
                }
                if (ph.Parent == note) {
                    if (ph.Error) {
                        return true;
                    }
                    found = true;
                }
            }
            return !found && upToDate && !note.lyric.StartsWith("+") && !note.lyric.StartsWith("-");
        }

        public UPhoneme? LastInPhrase(int start, int end) {
            if (phonemes == null) {
                return null;
            }
            // Note ends can be out of order even with sorted starts (overlapping notes).
            int limit = ordered ? FirstAtOrAfter(phonemes, end) : phonemes.Count;
            for (int i = limit - 1; i >= 0; --i) {
                var note = phonemes[i].Parent;
                if (note != null && !note.OverlapError && note.End > start && note.position < end) {
                    return phonemes[i];
                }
            }
            return null;
        }
    }
}
