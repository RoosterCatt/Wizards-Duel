using ArcanaDuel.Gl2D.Sound;
using ArcanaDuel.Play.Careers;
using ArcanaDuel.Play.Sound;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>The music follows the page, as in the WPF game (MainWindow.Music.cs).</summary>
public sealed partial class AppRouter
{
    private void FollowWithMusic(ScreenPage page, ScreenPage? before)
    {
        if (page is not CareerScreen) GlSounds.Walk?.Stop();
        if (GlSounds.Jukebox is { } jukebox && SceneOf(page, before) is { } scene) jukebox.Go(scene);
        if (page is CareerScreen walk) walk.World.Moved += () => { if (ReferenceEquals(current, walk) && SceneOf(walk) is { } there) GlSounds.Jukebox?.Go(there); };
    }

    internal SongScene? SceneOf(ScreenPage page, ScreenPage? before = null)
    {
        if (career is { } played) return SongScene.ForCareer(page.GetType().Name, page is DuelScreen && played.Fighting is { } fight ? CareerMap.For(fight.Place) : played.Place, played.Fighting?.Kind);
        var on = mView is { } view ? mRun ?? view.Me : run;
        return SongScene.For(page.GetType().Name, on?.Arc ?? 0, before is RunEventPage || mInDuel, ((page is DuelScreen ? before : page) as RunEventPage)?.Kind ?? mView?.NodeKind);
    }
}
