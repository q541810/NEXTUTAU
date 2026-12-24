using OpenUtau.Api;
using OpenUtau.Core;
using OpenUtau.Core.Ustx;
using Xunit;

namespace OpenUtau.Test.Core.USTx {
    [Collection(RenderSingletonCollection.Name)]
    public class UVoicePartPhonemizerTest {
        [Fact]
        public void RequestGroupsStopAtTheNextIndependentLyric() {
            var project = new UProject();
            var track = project.tracks[0];
            var part = new UVoicePart { position = 120, Duration = 960 };
            var first = project.CreateNote(60, 0, 240);
            first.lyric = "a [ah]";
            var last = project.CreateNote(64, 720, 240);
            last.lyric = "i";
            part.notes.Add(first);
            foreach (int position in new[] { 240, 480 }) {
                var extension = project.CreateNote(62, position, 240);
                extension.lyric = "+";
                part.notes.Add(extension);
            }
            part.notes.Add(last);
            part.Validate(new ValidateOptions { SkipPhonemizer = true }, project, track);

            var group = first.ToPhonemizerGroup(track, part);

            Assert.Collection(group,
                n => {
                    Assert.Equal("a", n.lyric);
                    Assert.Equal("ah", n.phoneticHint);
                    Assert.Equal(120, n.position);
                },
                n => Assert.Equal(360, n.position),
                n => Assert.Equal(600, n.position));
            Assert.Equal("i", Assert.Single(last.ToPhonemizerGroup(track, part)).lyric);
        }

        [Fact]
        public void ResponseUsesSortedNoteIndexesAcrossExtensions() {
            var project = new UProject();
            var first = project.CreateNote(60, 0, 240);
            var extension = project.CreateNote(62, 240, 240);
            extension.lyric = "+";
            var last = project.CreateNote(64, 480, 240);
            var part = new UVoicePart { notes = { last, extension, first }, Duration = 720 };
            part.SetPhonemizerResponse(new PhonemizerResponse {
                part = part,
                noteIndexes = new[] { 0, 2 },
                phonemes = new[] {
                    new[] {
                        new Phonemizer.Phoneme { phoneme = "k", position = 0, index = 3 },
                        new Phonemizer.Phoneme { phoneme = "a", position = 40, index = 1 },
                    },
                    new[] { new Phonemizer.Phoneme { phoneme = "i", position = 480 } },
                },
            });

            part.Validate(new ValidateOptions { SkipPhonemizer = true }, project, project.tracks[0]);

            Assert.Same(first, extension.Extends);
            Assert.Collection(part.phonemes,
                p => Assert.Same(first, p.Parent),
                p => Assert.Same(first, p.Parent),
                p => Assert.Same(last, p.Parent));
            Assert.Equal(new[] { 1, 3 }, first.phonemeIndexes);
            Assert.Empty(extension.phonemeIndexes);
            Assert.Equal(new[] { 0 }, last.phonemeIndexes);
        }
    }
}
