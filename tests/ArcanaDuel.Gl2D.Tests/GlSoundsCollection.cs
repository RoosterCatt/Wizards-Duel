using Xunit;

// This test project renders through our own GL stack. Off-screen renders use Draw2DSurface, which makes its own GL context,
// and the toolkit's shared font atlas (GlyphAtlas via the static UiFonts) keeps one alpha texture bound to the canvas it was
// last drawn with. That is correct single-threaded (the live game renders on one thread; EnsureTexture re-uploads when the
// canvas changes), but two render tests on parallel threads race the atlas's canvas/texture and throw
// "Not a texture of this canvas". There is also process-wide static state in GlSounds (Volume/MusicVolume + callbacks,
// mirroring the WPF Sounds). Rather than add production locks for a scenario that never happens in the single-threaded game,
// this GL-test project runs serially. (Production code is untouched.)
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace ArcanaDuel.Gl2D.Tests;

/// <summary>Kept for the classes already annotated <c>[Collection("GlSounds")]</c> (PageSpineTests, GlSoundsTests). With
/// parallelization disabled assembly-wide this is defensive, and documents that those classes share the static GlSounds global.</summary>
[CollectionDefinition("GlSounds")]
public sealed class GlSoundsCollection;
