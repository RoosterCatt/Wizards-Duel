using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using ArcanaDuel.App.Logic.Career;
using ArcanaDuel.Play.Careers;
using ArcanaDuel.Play.Sound;
using ArcanaDuel.Render.Draw2D;
using GL = ArcanaDuel.Render.Gl.Gl;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary><c>--deepfilm &lt;folder&gt; [seconds] [scenes]</c>: walks through some places in three dimensions and writes the pictures (60 a second, through ffmpeg) and what is heard. For showing it, not for measuring. Scenes: some of the names in <see cref="Scenes"/>, with commas; all without them.</summary>
internal static unsafe class DeepFilm
{
    private const int W = 1280, H = 720, Fps = 60;

    /// <summary>What happens in the film: each scene is played by a script that goes on with every picture. Everything is done as a player does it: keys, and the mouse for looking round.</summary>
    private static IEnumerable<(string Name, CareerPage Page, IEnumerable<bool> Script)> Scenes(double each)
    {
        var all = CareerShots.Deep(() => new DeepLook());
        CareerWorld Take(string name) => (CareerWorld)all.First(p => p.Name == name).Page;

        // Forward, once round the own wizard, on again; then an enemy walks its whole circle.
        var start = Take("deep-toaster-peak");
        yield return ("round", start, Play(Stand(start, 1), Ahead(start, 2), Round(start, 5), Stand(start, .5), Ahead(start, 1.5), ToEnemy(start), Stand(start, 9.5)));
        // To the own trainer while the windows are blue: in, X, learn, and out again.
        var teacher = Take("window-blue");
        yield return ("trainer", teacher, Play(Stand(teacher, 1.5), IntoHouse(teacher, "trainer-fire"), ToPerson(teacher), Press(teacher, CareerKey.Use), Stand(teacher, 2.5), Click(teacher, "LearnAll"), Stand(teacher, 2.5), Press(teacher, CareerKey.Back), Stand(teacher, .6), Out(teacher), Ahead(teacher, .8), Turn(teacher, 180), Stand(teacher, 2)));
        // Somebody secret.
        var secret = Take("film-snoozing-hollow");
        yield return ("secret", secret, Play(Before(secret, "secret-seller-2"), Stand(secret, .8), IntoHouse(secret, "secret-seller-2"), ToPerson(secret), Press(secret, CareerKey.Use), Stand(secret, 3), Press(secret, CareerKey.Back), Stand(secret, .6)));
        // Past dark houses; the map; to the big building, through the laundry, and into another world.
        var travel = Take("film-toaster-peak");
        yield return ("map", travel, Play(PastDark(travel), Press(travel, CareerKey.Map), Stand(travel, 3), Press(travel, CareerKey.Map), Stand(travel, .6)));
        var door = Take("film-bathtub-bay");
        yield return ("door", door, Play(Stand(door, 1.5), IntoHouse(door, "world-door"), ToPerson(door), Press(door, CareerKey.Use), Stand(door, 3), Press(door, CareerKey.Use), Stand(door, 2.5), Out(door), Ahead(door, 2)));
        // Close to a boss, which stands still, and to an enemy that walks across.
        var still = Take("deep-toaster-peak");
        yield return ("still", still, Play(Near(still, SpotKind.Boss, 620), Stand(still, 4)));
        var across = Take("deep-toaster-peak");
        yield return ("across", across, Play(Near(across, SpotKind.Enemy, 720), Stand(across, 12)));
        // One comes for a wizard who gets near.
        var chase = Take("deep-toaster-peak");
        chase.Game.Change(chase.Game.Mine with { Wizard = chase.Game.Mine.Wizard with { Level = 22 } });        // it leaves those far above it alone
        yield return ("chase", chase, Play(Comes(chase), Stand(chase, 5)));
        // From the road of the bay into the water, as far as one gets.
        var bay = Take("film-bathtub-bay");
        yield return ("bay", bay, Play(Into(bay, 90), Into(bay, -90)));
        // The town: once round a yard of three schools, a dark house, and the one who sells potions.
        var yard = Take("film-square");
        yield return ("yard", yard, Play(Yard(yard, "pond_fire", "pond_ice", "pond_storm")));
        var other = Take("film-square");
        yield return ("yard-two", other, Play(Yard(other, "pond_life", "pond_myth", "pond_death")));
        var dark = Take("film-square");
        yield return ("dark", dark, PastDark(dark));
        var potions = Take("film-square");
        yield return ("potions", potions, Play(Before(potions, "potions"), Stand(potions, .8), IntoHouse(potions, "potions"), ToPerson(potions), Stand(potions, 2), Out(potions), Stand(potions, 1)));
        // The spell deck: a card in, one out, pages, a school, the treasure cards.
        var deck = (CareerDeck)CareerShots.Decks().First(p => p.Name == "deck-34").Page;
        yield return ("deck", deck, Play(Over(deck, "Square_4", 1.5), Pick(deck, "Square_4"), Pick(deck, "Square_4"), Pick(deck, "PageOn"), Pick(deck, "PageOn"), Pick(deck, "Tab_ice"), Pick(deck, "Card_" + deck.Shown.First(s => s.SchoolId == "ice").Id),
            Pick(deck, "Treasure"), Pick(deck, "Treasure"), Over(deck, "Done", 1)));
        // Only steps.
        var steps = Take("film-square");
        yield return ("steps", steps, Play(Stand(steps, 1), Ahead(steps, each)));
    }

    private static IEnumerable<bool> Play(params IEnumerable<bool>[] parts) => parts.SelectMany(p => p);

    private static IEnumerable<bool> Stand(CareerWorld page, double seconds)
    {
        page.Key(CareerKey.Up, false);
        for (int i = 0; i < seconds * Fps; i++) yield return true;
    }

    private static IEnumerable<bool> Ahead(CareerWorld page, double seconds)
    {
        page.Key(CareerKey.Up, true);
        for (int i = 0; i < seconds * Fps; i++) yield return true;
        page.Key(CareerKey.Up, false);
    }

    private static IEnumerable<bool> Press(CareerWorld page, CareerKey key)
    {
        page.Key(key, true);
        yield return true;
        page.Key(key, false);
    }

    private static IEnumerable<bool> Click(CareerWorld page, string button)
    {
        if (!page.Click(button)) throw new InvalidOperationException($"There is no button {button}.");
        yield return true;
    }

    /// <summary>The mouse rests on something of the page.</summary>
    private static IEnumerable<bool> Over(CareerPage page, string id, double seconds)
    {
        var hot = page.Kit.Hots.FirstOrDefault(h => h.Id == id) ?? throw new InvalidOperationException($"There is no {id} on this page.");
        page.Move((hot.X + 20) * page.Kit.Scale, (hot.Y + 20) * page.Kit.Scale);
        for (int i = 0; i < seconds * Fps; i++) yield return true;
    }

    private static IEnumerable<bool> Pick(CareerPage page, string id)
    {
        foreach (bool _ in Over(page, id, .7)) yield return true;
        page.Click(id);
        for (int i = 0; i < .7 * Fps; i++) yield return true;
    }

    /// <summary>From pond to pond of three schools that stand together, as near as one likes to look at them.</summary>
    private static IEnumerable<bool> Yard(CareerWorld page, params string[] ponds)
    {
        var laid = PlaceLayout.Of(page.Game.World.At);
        var all = ponds.Select(name => laid.Things.First(t => t.Name == name)).ToArray();
        double x = all.Average(p => p.X), z = all.Average(p => p.Z);          // the middle of the yard
        page.Game.Walker.PutDeep(laid.Place, x, z);
        page.Game.Walker.TurnTo(Math.Atan2(all[0].Z - z, all[0].X - x) * 180 / Math.PI, 360);
        foreach (bool _ in Stand(page, 1.2)) yield return true;
        foreach (var pond in all)
        {
            foreach (bool _ in To(page, () => (pond.X, pond.Z), 700).Take(6 * Fps)) yield return true;
            foreach (bool _ in Stand(page, 1.2)) yield return true;
        }
    }

    private static IEnumerable<bool> Turn(CareerWorld page, double degrees)
    {
        double to = page.Game.Feet.Turn + degrees;
        for (int i = 0; i < 3 * Fps && Math.Abs(Walker.Angle(to - page.Game.Feet.Turn)) > .5; i++) { page.Game.Feet.TurnTo(to, 130.0 / Fps); yield return true; }
    }

    /// <summary>The left button is held and the mouse goes once round.</summary>
    private static IEnumerable<bool> Round(CareerWorld page, double seconds)
    {
        page.Look.Orbiting = true;
        for (int i = 0; i < seconds * Fps; i++) { page.Look.Orbit(360 / (seconds * Fps)); yield return true; }
        page.Look.Orbiting = false;
    }

    /// <summary>Walks to a point until it is that near, at most twenty seconds, or until something else is true.</summary>
    private static IEnumerable<bool> To(CareerWorld page, Func<(double X, double Z)> at, double near, Func<bool>? or = null)
    {
        page.Key(CareerKey.Up, true);
        for (int i = 0; i < 20 * Fps && page.Game.Feet.Away(at().X, at().Z) > near && or?.Invoke() != true; i++)
        {
            var me = page.Game.Feet;
            me.TurnTo(Math.Atan2(at().Z - me.Z, at().X - me.X) * 180 / Math.PI, 150.0 / Fps);
            yield return true;
        }
        page.Key(CareerKey.Up, false);
    }

    /// <summary>Beside the first of a kind, looking at it.</summary>
    private static IEnumerable<bool> Near(CareerWorld page, SpotKind kind, double away)
    {
        var laid = PlaceLayout.Of(page.Game.World.At);
        var spot = laid.Spots.Where(s => s.Kind == kind).MinBy(s => s.X)!;
        page.Game.Walker.PutDeep(laid.Place, spot.X - away, spot.Z);
        page.Game.Walker.TurnTo(Math.Atan2(spot.Z - page.Game.Walker.Z, spot.X - page.Game.Walker.X) * 180 / Math.PI, 360);
        yield return true;
    }

    /// <summary>Beside the first enemy that guards no chest, seen from the side.</summary>
    private static IEnumerable<bool> Comes(CareerWorld page)
    {
        var laid = PlaceLayout.Of(page.Game.World.At);
        var spot = laid.Spots.Where(s => s.Kind == SpotKind.Enemy && !CareerDuels.Branches.Contains(s.Number)).MinBy(s => s.X)!;
        page.Game.Walker.PutDeep(laid.Place, spot.X - 560, spot.Z);
        page.Game.Walker.Look(65);
        for (int i = 0; i < 9 * Fps; i++)
        {
            var now = page.Game.Spots.First(s => s.Kind == SpotKind.Enemy && s.Number == spot.Number);
            if (i % 15 == 0) Console.WriteLine($"{i / (double)Fps:0.00} s: {page.Game.Walker.Away(now.X, now.Z):0} away");
            yield return true;
        }
    }

    /// <summary>From the middle of the road to one side until it goes no further.</summary>
    private static IEnumerable<bool> Into(CareerWorld page, double side)
    {
        var laid = PlaceLayout.Of(page.Game.World.At);
        double x = laid.Start.X + 1500;
        page.Game.Walker.PutDeep(laid.Place, x, laid.MiddleAt(x));
        page.Game.Walker.Look(side);
        return Ahead(page, 3).Concat(Stand(page, 1));
    }

    private static LaidThing House(CareerWorld page, string home) => PlaceLayout.Of(page.Game.World.At).Things.First(t => t.Home == home);

    private static IEnumerable<bool> Before(CareerWorld page, string home)
    {
        var house = House(page, home);
        page.Game.Walker.PutDeep(page.Game.World.At, house.Before(1000).X, house.Before(1000).Z);
        page.Game.Walker.TurnTo(house.Turn + 150, 360);
        yield return true;
    }

    private static IEnumerable<bool> IntoHouse(CareerWorld page, string home)
    {
        var house = House(page, home);
        foreach (bool _ in To(page, () => house.Before(500), 120)) yield return true;
        foreach (bool _ in To(page, () => (house.X, house.Z), 1, () => page.Game.Room is not null)) yield return true;
        if (page.Game.Room is null) throw new InvalidOperationException($"It does not get into the house of {home}.");
        foreach (bool _ in Stand(page, 1.2)) yield return true;
    }

    private static IEnumerable<bool> ToPerson(CareerWorld page)
    {
        foreach (bool _ in To(page, () => (page.Game.Resident!.X, page.Game.Resident.Z), CareerWalk.Reach * .85)) yield return true;
        foreach (bool _ in Stand(page, .8)) yield return true;
    }

    private static IEnumerable<bool> Out(CareerWorld page)
    {
        foreach (bool _ in To(page, () => (-1100, 0), 1, () => page.Game.Room is null)) yield return true;
        foreach (bool _ in Stand(page, .8)) yield return true;
    }

    private static IEnumerable<bool> ToEnemy(CareerWorld page)
    {
        var first = PlaceLayout.Of(page.Game.World.At).Spots.Where(s => s.Kind == SpotKind.Enemy).MinBy(s => page.Game.Walker.Away(s.X, s.Z))!;
        return To(page, () => (first.X, first.Z), 780);
    }

    /// <summary>Along the road past a house nobody can go into.</summary>
    private static IEnumerable<bool> PastDark(CareerWorld page)
    {
        var laid = PlaceLayout.Of(page.Game.World.At);
        var dark = laid.Things.Where(t => t.Shut && t.X > laid.Start.X + 3000).MinBy(t => t.X)!;
        double x = dark.X - 1500;
        page.Game.Walker.PutDeep(laid.Place, x, laid.MiddleAt(x));
        page.Game.Walker.TurnTo(Math.Atan2(dark.Z - page.Game.Walker.Z, dark.X - page.Game.Walker.X) * 180 / Math.PI, 360);
        foreach (bool _ in Stand(page, 1.2)) yield return true;
        foreach (bool _ in To(page, () => dark.Before(500), 100)) yield return true;
        foreach (bool _ in To(page, () => (dark.X, dark.Z), 1, () => false).Take(2 * Fps)) yield return true;          // it stays shut
        foreach (bool _ in Stand(page, 1)) yield return true;
    }

    public static int Run(string folder, double each, string? scenes = null)
    {
        CareerWalk.Deep = true;
        Directory.CreateDirectory(folder);
        var here = typeof(DeepFilm).Assembly;
        var mixer = new Mixer { Volume = .8, MusicVolume = .5 };
        var songs = new Jukebox(here, mixer, () => { });
        var walk = new WalkSounds(mixer, WalkBook.In(here).Get, () => { }, seed: 5);
        Action<string> heard = what => walk.Once(what);
        int shown = 0;
        var piece = new short[Clip.Rate / Fps * 2];
        using var sound = new BinaryWriter(File.Create(Path.Combine(folder, "sound.raw")));
        using var coder = Process.Start(new ProcessStartInfo("ffmpeg", $"-y -loglevel error -f rawvideo -pix_fmt rgba -s {W}x{H} -r {Fps} -i - -vf vflip -c:v libx264 -preset veryfast -crf 19 -pix_fmt yuv420p \"{Path.Combine(folder, "picture.mp4")}\"") { RedirectStandardInput = true, UseShellExecute = false })!;
        var wanted = scenes?.Split(',');
        var pages = Scenes(each).Where(s => wanted is null || wanted.Contains(s.Name)).ToArray();
        Draw2DSurface.RenderRgba(W, H, canvas =>
        {
            int from;
            GL.glGetIntegerv(GL.FRAMEBUFFER_BINDING, &from);
            uint to, texture;
            GL.glGenTextures(1, &texture);
            GL.glBindTexture(GL.TEXTURE_2D, texture);
            GL.glTexImage2D(GL.TEXTURE_2D, 0, (int)GL.RGBA8, W, H, 0, GL.RGBA, GL.UNSIGNED_BYTE, null);
            GL.glGenFramebuffers(1, &to);
            GL.glBindFramebuffer(GL.FRAMEBUFFER, to);
            GL.glFramebufferTexture2D(GL.FRAMEBUFFER, GL.COLOR_ATTACHMENT0, GL.TEXTURE_2D, texture, 0);
            GL.glBindFramebuffer(GL.FRAMEBUFFER, (uint)from);
            var points = new byte[W * H * 4];
            foreach (var (_, page, script) in pages)
            {
                var host = new UiHost { Root = new CareerView(page) };
                var ears = new WalkEars();
                var world = page as CareerWorld;
                songs.Go(SongScene.ForCareer(nameof(CareerScreen), world?.Game.Place ?? CareerMap.For(CareerMap.Square), null)!);          // as in the game: the song of the place where the scene begins
                void Hear(double seconds) { if (world is not null) walk.Tick(ears.Of(world.Game, (DeepLook)world.Look), seconds); }
                Hear(0);
                System.Threading.Thread.Sleep(2500);          // songs and steps are read beside the game
                if (world is not null) world.Once += heard;
                host.Layout(W, H);
                host.Render(canvas);
                foreach (bool _ in script)
                {
                    shown++;
                    page.Tick(1.0 / Fps);
                    Hear(1.0 / Fps);
                    if (!mixer.Next(piece)) Array.Clear(piece);
                    foreach (short s in piece) sound.Write(s);
                    host.Layout(W, H);
                    host.Render(canvas);
                    canvas.Flush();
                    GL.glDisable(GL.SCISSOR_TEST);
                    GL.glBindFramebuffer(GL.READ_FRAMEBUFFER, (uint)from);
                    GL.glBindFramebuffer(GL.DRAW_FRAMEBUFFER, to);
                    GL.glBlitFramebuffer(0, 0, W, H, 0, 0, W, H, GL.COLOR_BUFFER_BIT, GL.NEAREST);
                    GL.glBindFramebuffer(GL.READ_FRAMEBUFFER, to);
                    fixed (byte* p = points) GL.glReadPixels(0, 0, W, H, GL.RGBA, GL.UNSIGNED_BYTE, p);
                    GL.glBindFramebuffer(GL.FRAMEBUFFER, (uint)from);
                    coder.StandardInput.BaseStream.Write(points);
                }
                if (world is not null) world.Once -= heard;
                walk.Stop();
            }
        });
        coder.StandardInput.Close();
        coder.WaitForExit();
        Console.WriteLine($"{pages.Length} places, {shown / Fps} seconds, ffmpeg {coder.ExitCode}");
        return coder.ExitCode;
    }
}
