using System;
using System.IO;
using System.Linq;
using K4os.Hash.xxHash;
using OpenUtau.Core.Render;
using OpenUtau.Core.Ustx;
using OpenUtau.Core.Util;
using Xunit;

namespace OpenUtau.Core {
    [Collection(RenderSingletonCollection.Name)]
    public class SineFallbackTest {
        static UProject CreateProject(out UTrack track, out UVoicePart part) {
            var project = new UProject();
            project.RegisterExpression(new UExpressionDescriptor("pitch deviation", Format.Ustx.PITD, -1200, 1200, 0) {
                type = UExpressionType.Curve,
            });
            foreach (var abbr in new[] { Format.Ustx.VEL, Format.Ustx.VOL, Format.Ustx.MOD, Format.Ustx.DIR, Format.Ustx.SHFT, Format.Ustx.CLR, Format.Ustx.CLRY }) {
                project.RegisterExpression(new UExpressionDescriptor(abbr, abbr, 0, 100, 0));
            }
            project.RegisterExpression(new UExpressionDescriptor("resampler", Format.Ustx.ENG, 0, 0, 0) {
                type = UExpressionType.Options,
                options = new string[] { "default" },
            });
            track = new UTrack(project);
            project.tracks.Add(track);
            track.RendererSettings.Validate(track);
            part = new UVoicePart { trackNo = 0 };
            project.parts.Add(part);
            return project;
        }

        static UNote MakeNote(int position, int duration, int tone) {
            var note = UNote.Create();
            note.position = position;
            note.duration = duration;
            note.tone = tone;
            return note;
        }

        static void Link(UNote first, UNote second) {
            first.Next = second;
            second.Prev = first;
        }

        [Fact]
        public void FromPartBuildsOnePhrasePerNote() {
            var project = CreateProject(out var track, out var part);
            var first = MakeNote(0, 480, 60);
            var second = MakeNote(480, 240, 64);
            Link(first, second);
            part.notes.Add(first);
            part.notes.Add(second);

            var phrases = RenderPhrase.FromPart(project, track, part);

            Assert.Equal(2, phrases.Count);
            Assert.All(phrases, phrase => Assert.Same(SineRenderer.Instance, phrase.renderer));
            Assert.Equal(480, phrases[0].duration);
            Assert.Equal(240, phrases[1].duration);
            Assert.Equal(60 * 100, phrases[0].pitches[0], 0);
            Assert.Equal(64 * 100, phrases[1].pitches[0], 0);
        }

        [Fact]
        public void FromPartSplitsPhrasesAtGaps() {
            var project = CreateProject(out var track, out var part);
            var first = MakeNote(0, 480, 60);
            var second = MakeNote(960, 240, 64);
            Link(first, second);
            part.notes.Add(first);
            part.notes.Add(second);

            var phrases = RenderPhrase.FromPart(project, track, part);

            Assert.Equal(2, phrases.Count);
            Assert.Equal(60 * 100, phrases[0].pitches[0], 0);
            Assert.Equal(64 * 100, phrases[1].pitches[0], 0);
        }

        [Fact]
        public void SinePhraseCoversExtendedNoteChain() {
            var project = CreateProject(out var track, out var part);
            var note1 = MakeNote(0, 480, 60);
            var note2 = MakeNote(480, 240, 60);
            note2.Extends = note1;
            note1.Next = note2;
            note2.Prev = note1;
            part.notes.Add(note1);
            part.notes.Add(note2);

            var phrases = RenderPhrase.FromPart(project, track, part);

            var phrase = Assert.Single(phrases);
            Assert.Equal(720, phrase.duration);
        }

        [Fact]
        public void SinePhrasePitchesApplyPitdCurve() {
            var project = CreateProject(out var track, out var part);
            part.notes.Add(MakeNote(0, 240, 60));
            var pitd = new UCurve(project.expressions[Format.Ustx.PITD]);
            pitd.xs.AddRange(new[] { 0, 240 });
            pitd.ys.AddRange(new[] { 100, 200 });
            part.curves.Add(pitd);

            var phrases = RenderPhrase.FromPart(project, track, part);

            var phrase = Assert.Single(phrases);
            Assert.Equal(60 * 100 + 100, phrase.pitches[0], 0);
            Assert.True(Math.Abs(phrase.pitches.Last() - (60 * 100 + 200)) < 1);
        }

        [Fact]
        public void AbsentDynamicsUsesTrackDefaultAndPreservesThePhraseCacheKey() {
            var project = CreateProject(out var track, out var part);
            project.RegisterExpression(new UExpressionDescriptor("dynamics", Format.Ustx.DYN, -240, 120, 0) {
                type = UExpressionType.Curve,
            });
            ExpressionDefaultResolver.ApplyTrackOverride(project, track, Format.Ustx.DYN, -60);
            part.notes.Add(MakeNote(0, 480, 60));

            var phrase = Assert.Single(RenderPhrase.FromPart(project, track, part));

            Assert.Equal(phrase.pitches.Length, phrase.dynamics.Length);
            Assert.All(phrase.dynamics, d => Assert.Equal((float)MusicMath.DecibelToLinear(-6), d));
            Assert.Empty(phrase.curves);

            // Existing cache files use BinaryWriter's per-sample encoding.
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            writer.Write(phrase.singer?.Id ?? "");
            writer.Write(phrase.renderer.ToString());
            writer.Write(phrase.wavtool ?? "");
            writer.Write(phrase.timeAxis.Timestamp);
            foreach (var phone in phrase.phones) {
                writer.Write(phone.hash);
            }
            Assert.Equal(XXH64.DigestOf(stream.ToArray()), phrase.preEffectHash);
            foreach (var samples in new[] {
                phrase.pitches, phrase.dynamics, phrase.gender, phrase.breathiness, phrase.toneShift,
                phrase.vocoderPitch, phrase.acousticF0Zero, phrase.tension, phrase.mouthOpening,
                phrase.voicing, phrase.xsy,
            }) {
                if (samples == null) {
                    writer.Write("null");
                } else {
                    foreach (float sample in samples) {
                        writer.Write(sample);
                    }
                }
            }
            Assert.Equal(XXH64.DigestOf(stream.ToArray()), phrase.hash);
        }

        [Fact]
        public void FromPartUsesPhonemesWhenSingerLoaded() {
            var project = CreateProject(out var track, out var part);
            track.Singer = new MockLoadedSinger();
            track.RendererSettings.Validate(track);
            part.notes.Add(MakeNote(0, 480, 60));

            Assert.False(SineRenderer.IsFallbackActive(track));

            var phoneme = new UPhoneme {
                position = 0,
                phoneme = "a",
                Parent = part.notes.First(),
            };
            part.phonemes.Add(phoneme);

            var phrases = RenderPhrase.FromPart(project, track, part);
            Assert.NotEmpty(phrases);
            Assert.All(phrases, phrase => Assert.NotSame(SineRenderer.Instance, phrase.renderer));
        }

        [Fact]
        public void PreferenceOffRemovesSineRenderer() {
            var project = CreateProject(out var track, out var part);
            part.notes.Add(MakeNote(0, 480, 60));

            var original = Preferences.Default.PlaySineWhenNoSinger;
            try {
                Preferences.Default.PlaySineWhenNoSinger = false;
                track.RendererSettings.Validate(track);
                Assert.Null(track.RendererSettings.Renderer);
                Assert.Null(Pipeline.PhraseSource.FromPart(project, track, part, 0));

                Preferences.Default.PlaySineWhenNoSinger = true;
                track.RendererSettings.Validate(track);
                Assert.Same(SineRenderer.Instance, track.RendererSettings.Renderer);
                Assert.NotNull(Pipeline.PhraseSource.FromPart(project, track, part, 0));
            } finally {
                Preferences.Default.PlaySineWhenNoSinger = original;
            }
        }

        [Fact]
        public void AssigningSingerReplacesSineRenderer() {
            var project = CreateProject(out var track, out var part);
            Assert.Same(SineRenderer.Instance, track.RendererSettings.Renderer);

            track.Singer = new MockLoadedSinger();
            track.RendererSettings.Validate(track);

            Assert.NotSame(SineRenderer.Instance, track.RendererSettings.Renderer);
        }

        class MockLoadedSinger : USinger {
            public MockLoadedSinger() {
                found = true;
                loaded = true;
            }
            public override string Id => "mock";
            public override string Name => "mock";
            public override USingerType SingerType => USingerType.Classic;
            public override System.Collections.Generic.IList<USubbank> Subbanks => new USubbank[0];
        }
    }
}
