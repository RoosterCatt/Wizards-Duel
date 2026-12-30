using ArcanaDuel.App.Sound;
using ArcanaDuel.Play.Careers;
using ArcanaDuel.Play.Sound;

namespace ArcanaDuel.App.Ui;

/// <summary>The music follows the page: every page comes through <see cref="System.Windows.Controls.ContentControl.Content"/>, so nothing else has to know about it.</summary>
internal sealed partial class MainWindow
{
    protected override void OnContentChanged(object oldContent, object newContent)
    {
        base.OnContentChanged(oldContent, newContent);
        KeepSettingsOver(newContent);
        if (newContent is null || Sounds.Jukebox is not { } jukebox) return;
        if (SceneOf(newContent, oldContent) is { } scene) jukebox.Go(scene);
        if (newContent is CareerScreen career) career.World.Moved += () => { if (ReferenceEquals(Content, career) && SceneOf(career) is { } there) jukebox.Go(there); };
    }

    internal SongScene? SceneOf(object page, object? before = null)
    {
        if (_career is { } career) return SongScene.ForCareer(page.GetType().Name, page is DuelScreen && career.Fighting is { } fight ? CareerMap.For(fight.Place) : career.Place, career.Fighting?.Kind);
        var run = _mView is { } view ? _mRun ?? view.Me : _run;
        return SongScene.For(page.GetType().Name, run?.Arc ?? 0, before is RunEventPage || _mInDuel, ((page is DuelScreen ? before : page) as RunEventPage)?.Kind ?? _mView?.NodeKind);
    }
}
