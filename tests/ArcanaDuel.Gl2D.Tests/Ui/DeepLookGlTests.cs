using ArcanaDuel.App.Logic.Career;
using ArcanaDuel.Art;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Careers;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Scene;
using ArcanaDuel.Render.Windowing;
using System.Numerics;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>Career mode in three dimensions (test of 2026-12-25): the camera, clicking on the ground, that every place is drawn, and that the test program leaves the player's own saves alone.</summary>
[Collection("GlSounds")]
public sealed class DeepLookGlTests : IDisposable
{
    private const int W = 1280, H = 720;
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wd-deep-" + Guid.NewGuid().ToString("N"));
    private readonly bool _on = NewLook.On, _wait = NewLook.Wait;
    private AppRouter? _router;

    public DeepLookGlTests() => (CareerWalk.Deep, NewLook.On, NewLook.Wait) = (true, true, true);

    public void Dispose()
    {
        _router?.SaveAndClose();
        (CareerWalk.Deep, NewLook.On, NewLook.Wait) = (false, _on, _wait);
        Sketch.Answer = null;
        try { if (Directory.Exists(_root)) Directory.Delete(_root, true); } catch (IOException) { }
    }

    private static CareerWorld Page(string name) => (CareerWorld)CareerShots.Deep(() => new DeepLook()).First(p => p.Name == name).Page;
    private static byte[] Draw(CareerPage page) => ChromeSheet.Render(new CareerView(page), W, H);

    [Theory]
    [InlineData("square", "fountain")]
    [InlineData("toaster-peak", "toaster")]
    [InlineData("toaster-peak", "lamp")]
    public void What_stands_on_the_ground_shows_its_whole_lower_edge(string where, string name)
    {
        var place = PaperPlace.Of(where)!;
        var t = place.Things.First(t => t.Of.Name.StartsWith(name, StringComparison.Ordinal) && t.Stand != PaperStand.Far);
        var p = t.Of.Colour;
        int low = Enumerable.Range(0, p.Height).Last(y => Enumerable.Range(0, p.Width).Any(x => p.Pixels[(y * p.Width + x) * 4 + 3] >= 235));
        Assert.InRange(t.Up + (t.Of.FootY - low) * t.Point, -.01, 3);
        Assert.False(t.Hangs);          // it has a shadow
    }

    [Fact]
    public void After_a_journey_the_pictures_of_a_place_go_to_the_graphics_card_a_few_at_a_time()
    {
        var page = Page("deep-toaster-peak");
        Assert.NotNull(PaperPlace.Of("toaster-peak"));       // made, so only the sending is left
        var each = new List<long>();
        long largest = PaperPlace.Of("toaster-peak")!.Pictures.Max(p => p.Pixels.LongLength);
        Draw2DSurface.RenderRgba(W, H, canvas =>
        {
            var host = new UiHost { Root = new CareerView(page) };
            var world = PaperWorld.On(canvas);
            NewLook.Wait = false;
            // Some pictures are still being made beside the game, so it goes on until nothing has come for a second.
            for (int i = 0; i < 3000 && (i < 200 || each.TakeLast(60).Any(b => b > 0)); i++)
            {
                long before = world.SentBytes;
                page.Tick(.016);
                host.Layout(W, H);
                host.Render(canvas);
                canvas.Flush();
                each.Add(world.SentBytes - before);
            }
        });
        Assert.True(largest > 2 * PaperWorld.AtOnce);                      // even the sky goes in slices
        Assert.True(each.Max() <= 2 * PaperWorld.AtOnce, $"{each.Max() / 1048576} MB in one picture");
        Assert.True(each.Count(b => b > 0) > 3);
        Assert.All(each.TakeLast(60), b => Assert.Equal(0, b));          // and then the place is there
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void What_is_behind_the_door_is_ready_before_one_goes_through(bool goIn)
    {
        const string where = "toaster-peak";
        var page = Page("deep-" + where);
        var game = page.Game;
        var house = PlaceLayout.Of(where).Things.First(t => t.Inside is not null);
        var (x, z) = house.Before(230);
        game.Walker.PutDeep(where, x, z);
        game.Walker.TurnTo(house.Turn + 180, 360);
        // Somebody who comes by a world door has never seen the street of that place.
        if (!goIn) { var door = house.Before(0); game.Walker.PutDeep(where, door.X, door.Z); Assert.True(game.Pass()); }
        int drawn = -1;
        Draw2DSurface.RenderRgba(W, H, canvas =>
        {
            var host = new UiHost { Root = new CareerView(page) };
            var look = (DeepLook)page.Look;
            void Frame() { host.Layout(W, H); host.Render(canvas); canvas.Flush(); }
            NewLook.Wait = false;
            string behind = goIn ? house.Inside! : where;
            var world = PaperWorld.On(canvas);
            for (int i = 0; i < 3000 && !world.Has(behind); i++) { Frame(); System.Threading.Thread.Sleep(2); }
            Assert.True(world.Has(behind), "it was not made ready");
            Assert.NotEqual(goIn, game.Room is not null);                  // still on this side
            if (goIn) { var door = house.Before(0); game.Walker.PutDeep(where, door.X, door.Z); }
            else game.Room!.PutDeep(house.Inside!, -1000, 0);
            Assert.True(game.Pass());
            int was = look.Drawn;
            Frame();
            drawn = look.Drawn;
            Assert.NotEqual(was, drawn);                                   // the very next picture is the other side
        });
        Assert.True(drawn > 5, $"{drawn} things");
    }

    private static int Beige(byte[] rgba) => Enumerable.Range(0, rgba.Length / 4).Count(i => Math.Abs(rgba[i * 4] - 0xe9) < 3 && Math.Abs(rgba[i * 4 + 1] - 0xdd) < 3 && Math.Abs(rgba[i * 4 + 2] - 0xc0) < 3);

    [Fact]
    public void Nobody_beside_the_picture_is_drawn()
    {
        var place = PaperPlace.Of("toaster-peak")!;
        var camera = new Camera(new(0, 300, 0), new(1000, 200, 0), 50 * MathF.PI / 180, (float)W / H, 40, 40000);
        var picture = place.Things[0].Of.Colour;
        PaperFigure Who(float x, float z) => new(picture, new(x, 0, z), -60, 200, 60, 0);
        int Drawn(params PaperFigure[] who)
        {
            int drawn = 0;
            Draw2DSurface.RenderRgba(W, H, canvas => { var world = PaperWorld.On(canvas); world.Draw(canvas, place, camera, 1e6f, 0, new(900, 0, 0), who, Array.Empty<GroundRing>()); drawn = world.Drawn; });
            return drawn;
        }
        int nobody = Drawn();
        Assert.Equal(nobody + 1, Drawn(Who(1000, 0)));
        Assert.Equal(nobody + 2, Drawn(Who(1000, 860), Who(1000, -860)));          // half of them is seen at the edge
        Assert.Equal(nobody, Drawn(Who(1000, 1600), Who(1000, -1600), Who(-1000, 0)));
    }

    [Fact]
    public void A_house_that_was_in_the_way_is_solid_as_soon_as_the_camera_has_gone_round()
    {
        var place = PaperPlace.Of("toaster-peak")!;
        var house = place.Things.First(t => t.Home is not null || t.Body is not null);
        var at = new Vector3(house.X, 0, house.Z);
        float far = house.Wide / 2 + house.Deep + 500;
        Draw2DSurface.RenderRgba(W, H, canvas =>
        {
            var world = PaperWorld.On(canvas);
            var me = at + new Vector3(far, 0, 0);
            // The camera on the far side of the house, then nearly on the spot, turned a little so that the house comes behind the wizard.
            bool See(Vector3 eye, float time)
            {
                var aim = me + new Vector3(0, 200, 0);
                world.Draw(canvas, place, new Camera(eye, aim, 50 * MathF.PI / 180, (float)W / H, 40, 40000), 1e6f, time, me, Array.Empty<PaperFigure>(), Array.Empty<GroundRing>());
                return world.Solid.Contains(house);
            }
            for (int i = 0; i < 60; i++) See(at + new Vector3(-far, 300, 0), i / 60f);
            Assert.False(See(at + new Vector3(-far, 300, 0), 1));          // it is in the way
            // Round the wizard in steps that are no jump.
            float turn = MathF.PI, time = 1;
            bool solid = false;
            while (turn > 0) { turn -= 150 / far; time += 1 / 60f; solid = See(me + new Vector3(MathF.Cos(turn) * 2 * far, 300, MathF.Sin(turn) * 2 * far), time); }
            Assert.True(solid, "a ghost far in front");
        });
    }

    /// <summary>One comes to another place through the room of the world door, or, with one key, right into its street.</summary>
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void Until_a_place_is_there_one_sees_no_empty_sheet(bool toRoom, bool first)
    {
        const string from = "salad-garden", to = "toaster-peak";          // the places before the garden are open
        var page = Page("deep-" + from);
        bool ready = true;
        var seen = Draw2DSurface.RenderRgba(W, H, canvas =>
        {
            var host = new UiHost { Root = new CareerView(page) };
            var world = PaperWorld.On(canvas);
            void Frame() { host.Layout(W, H); host.Render(canvas); canvas.Flush(); }
            var place = PaperPlace.Of(from)!;
            NewLook.Wait = false;
            if (!first) { for (int i = 0; i < 3000 && !world.IsReady(place); i++) { } Frame(); Assert.True(((DeepLook)page.Look).Drawn > 5); }
            Assert.Null(page.Game.Travel(to));
            Assert.NotNull(page.Game.Room);
            if (!toRoom) { page.Game.Room!.PutDeep(page.Game.Room.Place, -1000, 0); Assert.True(page.Game.Pass()); Assert.Null(page.Game.Room); }
            Frame();
            ready = world.Has(page.Game.Room?.Place ?? to);
        });
        Assert.False(ready, "the place was there at once: this shows nothing");
        Assert.InRange(Beige(seen), 0, W * H / 20);
    }

    [Fact]
    public void The_square_is_kept_and_what_one_left_for_good_is_not()
    {
        var square = PaperPlace.Of(CareerMap.Square);
        Draw2DSurface.RenderRgba(W, H, canvas =>
        {
            var world = PaperWorld.On(canvas);
            void Send(PaperPlace place)
            {
                NewLook.Wait = false;
                for (int i = 0; i < 3000 && !world.IsReady(place); i++) { }
                NewLook.Wait = true;
                Assert.True(world.Has(place.Laid.Place));
            }
            Send(square!);
            long most = 0;
            foreach (string to in new[] { "toaster-peak", "bathtub-bay", "salad-garden", "sandbox-desert", "bathtub-bay", "toaster-peak" })
            {
                Send(PaperPlace.Of(to)!);
                most = Math.Max(most, world.HeldBytes);
            }
            Assert.Same(square, PaperPlace.Of(CareerMap.Square));
            Assert.True(world.Has(CareerMap.Square), "coming home would not be at once");
            Assert.InRange(most, 1, 300L << 20);          // the square and two more, not all six
        });
    }

    [Fact]
    public void A_point_of_the_screen_and_the_ground_under_it_belong_together()
    {
        var page = Page("deep-toaster-peak");
        Draw(page);
        var look = (DeepLook)page.Look;
        foreach (var (x, y) in new[] { (960.0, 900.0), (300.0, 700.0), (1700.0, 1000.0) })
        {
            var (gx, gz) = look.Ground(x, y);
            var back = look.OnPage(new((float)gx, 0, (float)gz))!.Value;
            Assert.Equal(x, back.X, 0);
            Assert.Equal(y, back.Y, 0);
        }
        // The wizard stands in the middle, in the lower half, about a quarter of the screen high.
        var me = page.Game.Walker;
        var feet = look.OnPage(new((float)me.X, 0, (float)me.Z))!.Value;
        var hat = look.OnPage(new((float)me.X, 240, (float)me.Z))!.Value;
        Assert.InRange(feet.X, 940, 980);
        Assert.InRange(feet.Y, 700, 960);
        Assert.InRange(feet.Y - hat.Y, 200, 330);
        // Over the horizon one goes far ahead, not to nowhere.
        var (fx, fz) = look.Ground(960, 10);
        Assert.InRange(Math.Sqrt((fx - me.X) * (fx - me.X) + (fz - me.Z) * (fz - me.Z)), 2000, 7000);
    }

    [Fact]
    public void The_wheel_goes_nearer_and_the_mouse_looks_round()
    {
        var page = Page("deep-square");
        var look = (DeepLook)page.Look;
        double Far() => (look.Camera.Eye - new System.Numerics.Vector3((float)page.Game.Walker.X, 0, (float)page.Game.Walker.Z)).Length();
        double was = Far(), turn = page.Game.Walker.Turn;
        for (int i = 0; i < 4; i++) page.Wheel(1);
        for (int i = 0; i < 60; i++) page.Tick(.05);
        Assert.True(Far() < was * .8);
        page.Drag(100, 0);
        Assert.Equal(22, Walker.Angle(page.Game.Walker.Turn - turn), 1);
        for (int i = 0; i < 60; i++) page.Tick(.05);
        Assert.Equal(page.Game.Walker.Turn, look.Turn, 1);
    }

    [Fact]
    public void Every_place_is_drawn_and_has_its_things()
    {
        foreach (var (name, page) in CareerShots.Deep(() => new DeepLook()).Take(CareerMap.All.Count).Select(p => (p.Name, (CareerWorld)p.Page)))
        {
            var picture = Draw(page);
            var colours = new HashSet<int>();
            for (int i = 0; i < picture.Length; i += 4 * 97) colours.Add(picture[i] >> 4 << 8 | picture[i + 1] >> 4 << 4 | picture[i + 2] >> 4);
            Assert.True(colours.Count > 60, $"{name} has only {colours.Count} colours");
            Assert.True(((DeepLook)page.Look).Drawn > 40, $"{name} has only {((DeepLook)page.Look).Drawn} things in sight");
            var laid = PlaceLayout.Of(page.Game.World.At);
            Assert.Equal(laid.Things.Count, PaperPlace.Of(laid.Place)!.Things.Count(t => t.Stand != PaperStand.Far));      // no picture is missing
            // What stands around most is drawn in more than one way, and no single picture is most of a place (user, 2026-12-30).
            if (!CareerWalk.IsRoom(laid.Place) && laid.Place != CareerMap.Square)          // the square has thirty kinds of trees and plants of its own
            {
                var names = PaperPlace.Of(laid.Place)!.Things.Where(t => t.Stand != PaperStand.Far).Select(t => t.Of.Name).ToArray();
                Assert.True(names.Count(n => n.Contains('~')) > names.Length / 3, $"{laid.Place}: only {names.Count(n => n.Contains('~'))} of {names.Length} are another kind");
                Assert.True(names.GroupBy(n => n).Max(g => g.Count()) < names.Length / 3.5, $"{laid.Place}: {names.GroupBy(n => n).MaxBy(g => g.Count())!.Key} is everywhere");
            }
        }
    }

    [Fact]
    public void The_water_is_painted_deep_exactly_where_nobody_can_walk()
    {
        var place = PaperPlace.Of("bathtub-bay")!;
        var laid = place.Laid;
        Assert.True(place.IsWater);
        float Painted(double x, double z) => place.Edges[(int)Math.Round((z - laid.MinZ + 400) / PaperPlace.EdgeStep) * place.EdgesWide + (int)Math.Round((x - laid.MinX + 400) / PaperPlace.EdgeStep)];
        int deep = 0, shallow = 0;
        for (double x = laid.MinX; x < laid.MaxX; x += 90)
            for (double z = laid.MinZ; z < laid.MaxZ; z += 90)
            {
                var on = laid.Hold(x, z);
                bool stays = Math.Abs(on.X - x) + Math.Abs(on.Z - z) < .01;
                if (stays) { Assert.True(Painted(x, z) <= PlaceLayout.Verge + 24, $"deep where one walks: {x} {z}"); if (Painted(x, z) > 20) shallow++; }
                else if (Painted(x, z) > PlaceLayout.Verge + 24) { Assert.True(laid.Edge(on.X, on.Z) <= PlaceLayout.Verge + 1, $"one stands in the deep: {x} {z}"); deep++; }
            }
        Assert.True(deep > 200 && shallow > 200, $"deep {deep}, shallow {shallow}");
        // And the ways to the doors are shallow.
        foreach (var house in laid.Things.Where(t => t.Inside is not null))
            for (double o = 20; laid.Edge(house.Before(o).X, house.Before(o).Z) > PlaceLayout.Verge && o < 1200; o += 40)
                Assert.True(Painted(house.Before(o).X, house.Before(o).Z) < PlaceLayout.Verge, $"deep before a door: {house.Name} {o}");
    }

    [Fact]
    public void A_click_uses_what_is_in_reach_and_nothing_else()
    {
        var page = Page("deep-toaster-peak");
        Draw(page);
        var hot = page.Kit.Hots.Where(h => h.Id.StartsWith("Spot_Enemy", StringComparison.Ordinal) && h.X > 0 && h.X + h.W < page.Kit.W).OrderByDescending(h => h.W).First();
        double x = (hot.X + hot.W / 2) * page.Kit.Scale, y = (hot.Y + hot.H * .8) * page.Kit.Scale, from = page.Game.Walker.X;
        page.Press(x, y);
        page.Release(x, y);
        for (int i = 0; i < 20; i++) page.Tick(.05);
        Assert.Equal(from, page.Game.Walker.X);
        Assert.False(page.IsBusy);
        var totem = page.Game.Spots.First(s => s.Kind == SpotKind.Totem);
        page.Game.Walker.PutDeep("toaster-peak", totem.X - 200, totem.Z);
        page.Tick(.05);
        Draw(page);
        Assert.True(page.Click("Spot_Totem_0"));
        Assert.NotEqual("", page.Note);
    }

    /// <summary>The whole way in the window: a new wizard, a journey, and walking until somebody stands in the way.</summary>
    /// <summary>The router with a new fire wizard who stands at the beginning of Toaster Peak.</summary>
    private CareerWorld Begun()
    {
        Sketch.Answer = _ => true;
        new Settings { Speed = PlaySpeed.Instant, LastPlayer = new PlayerStore(Path.Combine(_root, "players")).SignIn("Tester", out _)!.Name }.Save(_root);
        _router = new AppRouter(_root, title: true) { HostPort = 0, NewRunSeed = () => 11 };
        _router.Host.Layout(W, H);
        typeof(AppRouter).GetMethod("ShowCareers", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance, Type.EmptyTypes)!.Invoke(_router, null);
        CareerShots.After(((CareerHomePage)_router.Current!).Home, "New_1", "School_fire", "NewStart");
        _router.Host.Layout(W, H);
        var world = Assert.IsType<CareerScreen>(_router.Current).World;
        Assert.Null(world.Game.Travel("toaster-peak"));
        Outside(world);
        return world;
    }

    /// <summary>Out of the big building with the world door, where a journey ends.</summary>
    private static void Outside(CareerWorld world)
    {
        world.Game.Room!.PutDeep(world.Game.House!.Inside!, -1000, 0);
        Assert.True(world.Game.Pass());
        Assert.Null(world.Game.Room);
    }

    /// <summary>How far the wizard comes in a second with W held down.</summary>
    private double InASecond()
    {
        _router!.Tick(.05);
        Draw2DSurface.RenderRgba(W, H, _router.Render);          // the page begins to run when it is drawn
        var walker = ((CareerScreen)_router.Current!).World.Game.Walker;
        walker.PutDeep("toaster-peak", 300, PlaceLayout.Of("toaster-peak").MiddleAt(300));
        _router.Tick(.05);                                       // it stands still first
        double from = walker.Way;
        _router.Dispatch(new WindowEvent(WindowEventKind.KeyDown, 0, 0, Key: Key.W));
        for (int i = 0; i < 60; i++) _router.Tick(1 / 60.0);
        _router.Dispatch(new WindowEvent(WindowEventKind.KeyUp, 0, 0, Key: Key.W));
        return walker.Way - from;
    }

    [Fact]
    public void After_a_fight_one_walks_as_fast_as_before()
    {
        Begun();
        double before = InASecond();
        Assert.InRange(before, 700, 900);
        for (int fight = 0; fight < 2; fight++)          // back from a fight, the bazaar or the deck: a new page each time
        {
            typeof(AppRouter).GetMethod("ShowCareerWorld", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(_router, null);
            _router!.Host.Layout(W, H);
            Assert.Equal(before, InASecond(), 0);
        }
    }

    [Fact]
    public void The_mouse_is_gone_while_its_right_button_turns_the_view()
    {
        var world = Begun();
        InASecond();
        double turn = world.Game.Walker.Turn;
        void Mouse(WindowEventKind what, int x, MouseButton button = MouseButton.None) => _router!.Dispatch(new WindowEvent(what, x, 300, Button: button));
        Assert.False(_router!.Host.PointerHidden);
        Mouse(WindowEventKind.MouseDown, 600, MouseButton.Right);
        Assert.True(_router.Host.PointerHidden);
        Mouse(WindowEventKind.MouseMove, 700);
        Assert.True(world.Game.Walker.Turn > turn);
        Mouse(WindowEventKind.MouseUp, 700, MouseButton.Right);
        Assert.False(_router.Host.PointerHidden);
        // A page that goes away with the button down gives it back.
        Mouse(WindowEventKind.MouseDown, 600, MouseButton.Right);
        typeof(AppRouter).GetMethod("ShowCareerWorld", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(_router, null);
        Assert.False(_router.Host.PointerHidden);
    }

    [Fact]
    public void A_house_has_walls_and_a_roof_all_round_and_its_front_stands_where_the_door_is()
    {
        int seen = 0;
        foreach (string where in new[] { "toaster-peak", "arc-1", "snoozing-hollow", "teapot-terrace" }.Where(w => CareerMap.All.Any(p => p.Id == w)))
        {
            var laid = PlaceLayout.Of(where);
            var place = PaperPlace.Of(where)!;
            foreach (var l in laid.Things.Where(t => (t.Inside is not null || t.Shut) && t.Body is not null))
            {
                double a = l.Turn * Math.PI / 180;
                // The front of the drawn body lies on the line of the door.
                var t = place.Things.Where(t => t.Body is not null).MinBy(t => (t.X - l.X) * (t.X - l.X) + (t.Z - l.Z) * (t.Z - l.Z))!;
                Assert.NotNull(t.Back);
                double front = (t.X - l.X) * Math.Cos(a) + (t.Z - l.Z) * Math.Sin(a) + t.Deep / 2;
                double size = l.Home == "world-door" ? 1.6 : 1;                  // the big building of the island
                Assert.InRange(front - l.Deep / 2, l.Body == "round" ? -170 * size : -.5, l.Body == "round" ? 70 * size : .5);
                Assert.True(t.Deep > t.Wide * .25, $"{l.Name} in {where} is only {t.Deep:0} deep for {t.Wide:0}");
                var points = t.Body!.Points;
                for (int i = 0; i < points.Length; i++) Assert.True(float.IsFinite(points[i]), $"{l.Name}: a corner is nowhere");
                Assert.Equal(0, t.Body.Fronts % 3);
                Assert.Equal(0, points.Length % (3 * PaperBody.Each));
                // As high and nearly as wide as its picture.
                double high = Enumerable.Range(0, points.Length / PaperBody.Each).Max(i => points[i * PaperBody.Each + 1]);
                Assert.InRange(high, t.Of.FootY * .88, t.Of.FootY);
                seen++;
            }
        }
        Assert.True(seen > 10);
    }

    /// <summary>The coffee pot of the desert had its handle drawn out over its whole side, as black and white stripes (seen 2026-12-28). Lines of ink that belong to the drawing are up to 17 percent of a side.</summary>
    [Fact]
    public void No_house_has_its_ink_drawn_out_over_its_side()
    {
        var bad = new List<string>();
        int seen = 0;
        foreach (var where in CareerMap.All)
        {
            var place = PaperPlace.Of(where.Id)!;
            foreach (var t in place.Things.Where(t => place.PaintedSides.ContainsKey(t.Of)).DistinctBy(t => t.Of))
            {
                var points = place.PaintedSides[t.Of].Points;
                var p = t.Back!.Colour;
                double all = 0, drawnOut = 0;
                for (int i = 0; i < points.Length; i += 6 * PaperBody.Each)
                {
                    // The back corner and the front corner of a strip, and what is between them on the picture.
                    int f = i + 2 * PaperBody.Each;
                    double long_ = Math.Sqrt(Math.Pow(points[i] - points[i + PaperBody.Each], 2) + Math.Pow(points[i + 1] - points[i + PaperBody.Each + 1], 2));
                    int border = 0;
                    for (int k = 0; k <= 8; k++)
                    {
                        int x = (int)Math.Clamp((points[i + 5] + (points[f + 5] - points[i + 5]) * k / 8) * p.Width, 0, p.Width - 1), y = (int)Math.Clamp((points[i + 6] + (points[f + 6] - points[i + 6]) * k / 8) * p.Height, 0, p.Height - 1);
                        int at = (y * p.Width + x) * 4;
                        if (Math.Max(p.Pixels[at], Math.Max(p.Pixels[at + 1], p.Pixels[at + 2])) < 62 || p.Pixels[at + 3] < 215) border++;
                    }
                    all += long_;
                    if (border >= 8) drawnOut += long_;
                }
                seen++;
                if (drawnOut > all * .185) bad.Add($"{where.Id} {t.Of.Name}: {drawnOut / all:P0}");
            }
        }
        Assert.True(seen > 60, $"{seen}");
        Assert.True(bad.Count == 0, string.Join(", ", bad));
    }

    /// <summary>A blown up house (the teapots) followed the steps of its grid at the rim, and looked torn there from the side.</summary>
    [Fact]
    public void A_blown_up_body_is_smooth_at_its_rim()
    {
        const int size = 420, middle = size / 2, r = 190;
        var pixels = new byte[size * size * 4];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                if ((x - middle) * (x - middle) + (y - middle) * (y - middle) < r * r) pixels.AsSpan((y * size + x) * 4, 4).Fill(255);
        var picture = new ArcanaDuel.Art.Picture(size, size, pixels, 1, 0, 0);
        var points = PaperBody.Of(new ArcanaDuel.Art.WalkThing("ball", picture, picture, middle, size, 1), "round", 0)!.Points;
        // How thick it is close to the rim, against how thick a ball is there; only the upper half, below it stands open on the ground.
        var rim = new List<(double Turn, double Thick)>();
        double body = r - 13, crooked = 0;
        for (int i = 0; i < points.Length; i += PaperBody.Each)
        {
            double x = points[i], y = points[i + 1] - middle, z = points[i + 2], away = Math.Sqrt(x * x + y * y);
            if (y > 30 && z == 0) crooked = Math.Max(crooked, Math.Acos(Math.Min(1, (points[i + 3] * x + points[i + 4] * y) / away)) * 180 / Math.PI);
            if (y > 30 && z > 0 && away > body * .9 && away < body * .985) rim.Add((Math.Atan2(y, x) * 180 / Math.PI, z / Math.Sqrt(body * body - away * away)));
        }
        Assert.True(rim.Count > 200);
        double worst = rim.Max(p => rim.Where(q => Math.Abs(q.Turn - p.Turn) < 6).Max(q => Math.Abs(q.Thick / p.Thick - 1)));
        Assert.True(crooked < 4, $"at the rim it looks {crooked:0.0} degrees past the way out");
        Assert.True(worst < .2, $"beside each other it is {worst:P0} thicker or thinner");
    }

    [Fact]
    public void A_house_between_the_camera_and_the_wizard_goes_away_and_stays_away()
    {
        var page = Page("house-in-barn-180");
        for (int i = 0; i < 30; i++)
        {
            Draw(page);
            page.Tick(.05);
            if (i is 0 or > 8) Assert.Equal(0, ((DeepLook)page.Look).Fading);
        }
    }

    [Theory]
    [InlineData("in-manor")]
    [InlineData("in-hat")]
    [InlineData("in-barn")]
    public void No_house_stands_between_the_camera_and_the_wizard_wherever_one_stands_round_it(string inside)
    {
        var page = Page($"house-{inside}-0");
        var look = (DeepLook)page.Look;
        var me = page.Game.Walker;
        string place = page.Game.World.At;
        var of = PlaceLayout.Of(place).Things.Where(t => t.Inside == inside || t.Shut && t.Name.StartsWith(inside[3..], StringComparison.Ordinal)).MinBy(t => me.Away(t.X, t.Z))!;
        var bad = new List<string>();
        var host = new UiHost { Root = new CareerView(page) };
        host.Layout(W, H);
        // All on one canvas, as in the game: a canvas for each picture would load the whole place each time.
        Draw2DSurface.RenderRgba(W, H, canvas =>
        {
        foreach (int away in new[] { 300, 700, 1150 })
            for (int degrees = 0; degrees < 360; degrees += 12)
                foreach (int turned in new[] { 0, 70, -70 })
                {
                    double a = degrees * Math.PI / 180;
                    me.PutDeep(place, of.X + Math.Cos(a) * away, of.Z + Math.Sin(a) * away);
                    me.TurnTo(degrees + 180 + turned, 360);
                    for (int i = 0; i < 30; i++) page.Tick(.05);
                    host.Render(canvas);
                    canvas.Flush();
                    var eye = look.Camera.Eye;
                    foreach (var t in look.Solid.Where(t => t.Body is not null && !t.IsWall))
                    {
                        double turn = t.Turn * Math.PI / 180;
                        for (double part = .05; part < .96; part += .01)
                        {
                            double x = eye.X + (me.X - eye.X) * part - t.X, z = eye.Z + (me.Z - eye.Z) * part - t.Z, y = eye.Y + (130 - eye.Y) * part;
                            double front = x * Math.Cos(turn) + z * Math.Sin(turn), side = -x * Math.Sin(turn) + z * Math.Cos(turn);
                            if (y < t.High * .6 && Math.Abs(front) < t.Deep * .47 && Math.Abs(side) < t.Wide * .42) { bad.Add($"{t.Of.Name} at {degrees} degrees, {away} away, turned {turned}"); break; }
                        }
                    }
                }
        });
        Assert.True(bad.Count == 0, $"{bad.Count}: {string.Join("; ", bad.Take(12))}");
    }

    [Fact]
    public void Nothing_of_a_place_stays_on_the_graphics_card_when_its_canvas_is_gone()
    {
        int before = PaperWorld.Living;
        var page = Page("deep-toaster-peak");
        for (int i = 0; i < 3; i++) Draw(page);
        Assert.Equal(before, PaperWorld.Living);
    }

    [Fact]
    public void An_enemy_that_looks_away_shows_its_back_if_one_is_drawn()
    {
        bool Has(string name) => name == "foe.wandering-dust-bunny.back";
        Assert.Equal("foe.wandering-dust-bunny.back", DeepLook.FoeSide("foe.wandering-dust-bunny", true, Has));
        Assert.Equal("foe.wandering-dust-bunny", DeepLook.FoeSide("foe.wandering-dust-bunny", false, Has));
        Assert.Equal("foe.nutcracker-crab", DeepLook.FoeSide("foe.nutcracker-crab", true, Has));          // no back is drawn: its front, as before
        Assert.Equal("rogue.chest", DeepLook.FoeSide("rogue.chest", true, _ => true));
    }

    [Fact]
    public void A_stall_has_air_between_its_counter_and_its_awning_from_the_side_too()
    {
        var place = PaperPlace.Of(CareerMap.Square)!;
        int seen = 0;
        foreach (var (of, body) in place.PaintedSides.Where(s => s.Key.Name.StartsWith("stall", StringComparison.Ordinal)))
        {
            var walls = Enumerable.Range(0, body.Points.Length / (6 * PaperBody.Each)).Select(i => i * 6 * PaperBody.Each).Where(i => Math.Abs(body.Points[i + 3]) > .9f).Select(i => (double)body.Points[i + 1] / of.FootY).ToArray();
            Assert.Contains(walls, y => y < .25);           // the counter
            Assert.Contains(walls, y => y > .8);            // the awning
            Assert.DoesNotContain(walls, y => y is > .48 and < .56);
            seen++;
        }
        Assert.True(seen > 0);
    }

    [Fact]
    public void One_walks_through_a_door_with_the_key_and_comes_out_again()
    {
        var world = Begun();
        var heard = new List<string>();
        world.Once += heard.Add;
        InASecond();
        var house = PlaceLayout.Of("toaster-peak").Things.First(t => t.Inside is not null);
        world.Game.Walker.PutDeep("toaster-peak", house.Before(400).X, house.Before(400).Z);
        world.Game.Walker.TurnTo(house.Turn + 180, 360);
        void Hold(Key key, Func<bool> until)
        {
            _router!.Dispatch(new WindowEvent(WindowEventKind.KeyDown, 0, 0, Key: key));
            for (int i = 0; i < 400 && !until(); i++) _router.Tick(1 / 60.0);
            Assert.True(until());
            _router.Dispatch(new WindowEvent(WindowEventKind.KeyUp, 0, 0, Key: key));
        }
        Hold(Key.W, () => world.Game.Room is not null);
        for (int i = 0; i < 90; i++) _router!.Tick(1 / 60.0);
        Assert.Equal(new[] { "door open", "door shut" }, heard);
        Assert.Equal(house.Inside, world.Game.Feet.Place);
        Draw2DSurface.RenderRgba(W, H, _router!.Render);
        Assert.InRange((((DeepLook)world.Look).Camera.Eye - ((DeepLook)world.Look).Camera.Target).Length(), 300, 620);          // the camera is nearer in a room
        Hold(Key.S, () => world.Game.Room is null);
        for (int i = 0; i < 90; i++) _router.Tick(1 / 60.0);
        Assert.Null(world.Game.Room);           // not in again at once
        Assert.Equal(4, heard.Count);
    }

    [Fact]
    public void Enter_colours_the_next_part_and_the_wizard_walks_on_when_it_is_done()
    {
        var world = Begun();
        var heard = new List<string>();
        world.Once += heard.Add;
        InASecond();
        var laid = PlaceLayout.Of("toaster-peak");
        double stop = laid.Parts[0] - CareerWalk.Before;
        world.Game.Walker.PutDeep("toaster-peak", stop, laid.MiddleAt(stop));
        _router!.Tick(.05);
        Draw2DSurface.RenderRgba(W, H, _router.Render);
        Assert.Contains(world.Kit.Hots, h => h.Id == "Colour");
        _router.Dispatch(new WindowEvent(WindowEventKind.KeyDown, 0, 0, Key: Key.Enter));
        _router.Dispatch(new WindowEvent(WindowEventKind.KeyUp, 0, 0, Key: Key.Enter));
        Assert.Equal(new[] { "colour" }, heard);
        double way = world.Game.Walker.Way;
        _router.Dispatch(new WindowEvent(WindowEventKind.KeyDown, 0, 0, Key: Key.W));
        for (int i = 0; i < 60; i++) _router.Tick(1 / 60.0);
        Assert.Equal(way, world.Game.Walker.Way);              // it stands while it casts
        Draw2DSurface.RenderRgba(W, H, _router.Render);
        Assert.DoesNotContain(world.Kit.Hots, h => h.Id == "Colour");
        for (int i = 0; i < 90; i++) _router.Tick(1 / 60.0);
        Assert.Null(world.Look.Wave);
        Assert.True(world.Game.Walker.Way > way);
        Assert.Equal(laid.Parts[1], CareerWalk.Coloured(world.Game.World));
    }

    [Fact]
    public void The_spell_moves_the_border_of_the_colours_on_the_screen()
    {
        int Colourful(string name) { var p = Draw(Page(name)); int n = 0; for (int i = 0; i < p.Length; i += 4) if (Math.Max(p[i], Math.Max(p[i + 1], p[i + 2])) - Math.Min(p[i], Math.Min(p[i + 1], p[i + 2])) > 60) n++; return n; }
        int before = Colourful("colour-toaster-peak-00"), after = Colourful("colour-toaster-peak-40");
        Assert.True(after > before * 1.15, $"{before} coloured points before the spell, {after} after it");
    }

    [Fact]
    public void A_click_does_not_make_the_wizard_walk()
    {
        var walker = Begun().Game.Walker;
        InASecond();
        double way = walker.Way;
        void Mouse(WindowEventKind what, int x, int y, MouseButton button = MouseButton.None) => _router!.Dispatch(new WindowEvent(what, x, y, Button: button));
        for (int i = 0; i < 40; i++)
        {
            var (x, y) = (100 + i % 8 * 150, 250 + i / 8 * 80);
            Mouse(WindowEventKind.MouseMove, x, y);
            Mouse(WindowEventKind.MouseDown, x, y, MouseButton.Left);
            _router!.Tick(.05);
            Mouse(WindowEventKind.MouseUp, x, y, MouseButton.Left);
            _router.Tick(.05);
        }
        Mouse(WindowEventKind.MouseDown, 600, 400, MouseButton.Right);          // nor the right button alone
        _router!.Tick(.05);
        Assert.Equal(way, walker.Way);
    }

    // ---- user, 2026-12-27, after an evening with the test

    [Theory]
    [InlineData(MouseButton.Right, MouseButton.Left)]
    [InlineData(MouseButton.Left, MouseButton.Right)]
    public void Both_buttons_of_the_mouse_make_the_wizard_run(MouseButton first, MouseButton second)
    {
        var world = Begun();
        InASecond();
        world.Game.Walker.PutDeep("toaster-peak", 300, PlaceLayout.Of("toaster-peak").MiddleAt(300));
        Seen(world);
        var walker = world.Game.Walker;
        double way = walker.Way;
        void Mouse(WindowEventKind what, MouseButton button) => _router!.Dispatch(new WindowEvent(what, 960, 400, Button: button));
        Mouse(WindowEventKind.MouseDown, first);
        for (int i = 0; i < 10; i++) _router!.Tick(1 / 60.0);
        Assert.Equal(way, walker.Way);                                  // CONTROL: one is not enough
        Mouse(WindowEventKind.MouseDown, second);
        for (int i = 0; i < 10; i++) _router!.Tick(1 / 60.0);
        Assert.True(walker.Way > way + 40, $"it went {walker.Way - way:0}");
        Assert.True(_router!.Host.PointerHidden);
        Mouse(WindowEventKind.MouseUp, second);
        _router.Tick(1 / 60.0);
        way = walker.Way;
        for (int i = 0; i < 10; i++) _router.Tick(1 / 60.0);
        Assert.Equal(way, walker.Way);
        Mouse(WindowEventKind.MouseUp, first);
        Assert.False(_router.Host.PointerHidden);
        Assert.Equal("None", world.Shown);
    }

    [Fact]
    public void One_walks_on_with_the_map_open_and_a_door_closes_it()
    {
        var world = Begun();
        InASecond();
        world.Game.Walker.PutDeep("toaster-peak", 300, PlaceLayout.Of("toaster-peak").MiddleAt(300));
        Seen(world);
        Tap(Key.N);
        Assert.Equal("Here", world.Shown);
        double way = world.Game.Walker.Way;
        _router!.Dispatch(new WindowEvent(WindowEventKind.KeyDown, 0, 0, Key: Key.W));
        for (int i = 0; i < 20; i++) _router.Tick(1 / 60.0);
        Assert.True(world.Game.Walker.Way > way + 40);
        Assert.Equal("Here", world.Shown);
        var house = PlaceLayout.Of("toaster-peak").Things.First(t => t.Inside is not null);
        world.Game.Walker.PutDeep("toaster-peak", house.Before(300).X, house.Before(300).Z);
        world.Game.Walker.TurnTo(house.Turn + 180, 360);
        for (int i = 0; i < 200 && world.Game.Room is null; i++) _router.Tick(1 / 60.0);
        Assert.NotNull(world.Game.Room);
        Assert.Equal("None", world.Shown);
        _router.Dispatch(new WindowEvent(WindowEventKind.KeyUp, 0, 0, Key: Key.W));
    }

    [Fact]
    public void Mark_and_recall_have_keys_and_boards_and_their_sounds()
    {
        var world = Begun();
        var heard = new List<string>();
        world.Once += heard.Add;
        InASecond();
        var laid = PlaceLayout.Of("toaster-peak");
        world.Game.Walker.PutDeep("toaster-peak", 420, laid.MiddleAt(420));
        Seen(world);
        foreach (string id in new[] { "Mark", "Home" }) Assert.Contains(world.Kit.Hots, h => h.Id == id);
        Tap(Key.PageUp);
        Assert.Equal("You have not marked a place yet.", world.Note);
        Tap(Key.PageDown);
        Assert.Equal(CareerWords.Marked, world.Note);
        Assert.Equal("toaster-peak", world.Game.Mine.Mark!.Place);
        void Wait() { for (int i = 0; i < 90; i++) _router!.Tick(1 / 60.0); }
        Tap(Key.Home);
        Assert.Equal("toaster-peak", world.Game.World.At);              // the spell takes its time
        Wait();
        Assert.Equal("square", world.Game.World.At);
        Seen(world);
        Assert.True(world.Click("Recall"));
        Wait();
        Assert.Equal(("toaster-peak", 420.0), (world.Game.World.At, Math.Round(world.Game.Walker.X)));
        Assert.Null(world.Game.Room);
        Assert.Equal(new[] { "mark", "recall", "recall" }, heard);
        // The map shows the mark, and who keeps the dungeon.
        world.Game.Change(world.Game.Mine.With("toaster-peak", world.Game.Mine.StateOf("toaster-peak") with { Seen = 1e6, Beaten = new[] { 7 } }));
        world.OpenMap();
        Seen(world);
    }

    [Fact]
    public void The_backpack_and_the_keys_lead_to_the_same_pages()
    {
        var world = Begun();
        Seen(world);
        Tap(Key.B);
        Seen(world);
        var popup = ((CareerScreen)_router!.Current!).Popup!;
        popup.Show(BackpackPopup.Tab.Deck);                             // its Deck board
        Assert.IsType<CareerDeckPage>(_router.Current);                 // the same book as with P
        Seen(world);                                                    // the keys go to the new page with its first picture
        foreach (var (key, tab) in new[] { (Key.B, BackpackPopup.Tab.Gear), (Key.C, BackpackPopup.Tab.Stats) })
        {
            Tap(key);
            Assert.Equal(tab, Assert.IsType<CareerScreen>(_router.Current).Popup?.Shown);
            Seen(world);
            Tap(Key.P);
            Assert.IsType<CareerDeckPage>(_router.Current);
            Seen(world);
        }
        Tap(Key.N);
        Assert.Equal("Here", Assert.IsType<CareerScreen>(_router.Current).World.Shown);
    }

    [Fact]
    public void Walking_into_an_enemy_begins_the_fight()
    {
        Sketch.Answer = _ => true;
        new Settings { Speed = PlaySpeed.Instant, LastPlayer = new PlayerStore(Path.Combine(_root, "players")).SignIn("Tester", out _)!.Name }.Save(_root);
        _router = new AppRouter(_root, title: true) { HostPort = 0, NewRunSeed = () => 11 };
        _router.Host.Layout(W, H);
        typeof(AppRouter).GetMethod("ShowCareers", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance, Type.EmptyTypes)!.Invoke(_router, null);
        CareerShots.After(((CareerHomePage)_router.Current!).Home, "New_1", "School_fire", "NewStart");
        _router.Host.Layout(W, H);
        var world = Assert.IsType<CareerScreen>(_router.Current).World;
        Assert.IsType<DeepLook>(world.Look);
        Assert.Null(world.Game.Travel("toaster-peak"));
        Outside(world);
        _router.Tick(.05);
        Draw2DSurface.RenderRgba(W, H, _router.Render);
        var enemy = CareerWalk.Spots("toaster-peak").Where(s => s.Kind == SpotKind.Enemy).MinBy(s => s.X)!;
        world.Game.Walker.PutDeep("toaster-peak", enemy.X - 700, enemy.Z);
        _router.Dispatch(new WindowEvent(WindowEventKind.KeyDown, 0, 0, Key: Key.W));
        for (int i = 0; i < 60 && _router.CurrentRoute != AppRouter.Route.Duel; i++) _router.Tick(.05);
        Assert.Equal(AppRouter.Route.Duel, _router.CurrentRoute);
    }

    // ---- round 3 (user, 2026-12-25 evening): keys as in the game they know, the camera on the left button, world doors, people in their houses

    private void Tap(Key key)
    {
        _router!.Dispatch(new WindowEvent(WindowEventKind.KeyDown, 0, 0, Key: key));
        _router.Dispatch(new WindowEvent(WindowEventKind.KeyUp, 0, 0, Key: key));
        _router.Host.Layout(W, H);
    }

    private void Seen(CareerWorld world) { _router!.Tick(.05); Draw2DSurface.RenderRgba(W, H, _router.Render); }

    [Fact]
    public void X_uses_what_is_near()
    {
        var world = Begun();
        var totem = world.Game.Spots.First(s => s.Kind == SpotKind.Totem);
        world.Game.Walker.PutDeep("toaster-peak", totem.X - 200, totem.Z);
        Seen(world);
        string before = world.Note;
        Tap(Key.X);
        Assert.NotEqual(before, world.Note);
    }

    [Fact]
    public void The_left_button_turns_the_camera_round_the_wizard_until_it_walks_on()
    {
        var world = Begun();
        InASecond();
        world.Game.Walker.PutDeep("toaster-peak", 300, PlaceLayout.Of("toaster-peak").MiddleAt(300));          // far from the first enemy
        _router!.Tick(.05);
        var look = (DeepLook)world.Look;
        double turn = world.Game.Walker.Turn, view = look.Turn;
        void Mouse(WindowEventKind what, int x, MouseButton button = MouseButton.None) => _router!.Dispatch(new WindowEvent(what, x, 260, Button: button));
        Mouse(WindowEventKind.MouseMove, 300);
        Mouse(WindowEventKind.MouseDown, 300, MouseButton.Left);
        Assert.False(_router!.Host.PointerHidden);                      // a click is only a click
        for (int x = 320; x <= 740; x += 20) Mouse(WindowEventKind.MouseMove, x);
        Assert.True(_router.Host.PointerHidden);
        _router.Tick(.05);
        Assert.Equal(turn, world.Game.Walker.Turn, 6);                  // the wizard stands as it stood
        Assert.True(Math.Abs(Walker.Angle(look.Turn - view)) > 120, $"the camera went from {view:0} to {look.Turn:0}");
        Mouse(WindowEventKind.MouseUp, 1100, MouseButton.Left);
        Assert.False(_router.Host.PointerHidden);
        for (int i = 0; i < 30; i++) _router.Tick(1 / 60.0);
        Assert.True(Math.Abs(Walker.Angle(look.Turn - view)) > 120);          // it stays there while the wizard stands
        _router.Dispatch(new WindowEvent(WindowEventKind.KeyDown, 0, 0, Key: Key.W));
        for (int i = 0; i < 12; i++) _router.Tick(1 / 60.0);
        _router.Dispatch(new WindowEvent(WindowEventKind.KeyUp, 0, 0, Key: Key.W));
        for (int i = 0; i < 78; i++) _router.Tick(1 / 60.0);             // one step is enough: it comes all the way back
        double off = Math.Abs(Walker.Angle(look.Turn - world.Game.Walker.Turn));
        Assert.True(off < 5, $"still {off:0.0} off; the wizard walks: {world.Game.Walker.Walks}, room {world.Game.Room is not null}, page {world.Shown}, turn {turn:0} to {world.Game.Walker.Turn:0}");
    }

    [Fact]
    public void The_book_keys_open_their_page_and_close_it_again()
    {
        var world = Begun();
        var screen = (CareerScreen)_router!.Current!;
        Seen(world);
        foreach (var (key, tab) in new[] { (Key.B, BackpackPopup.Tab.Gear), (Key.C, BackpackPopup.Tab.Stats), (Key.Escape, BackpackPopup.Tab.Settings) })
        {
            Tap(key);
            Assert.Equal(tab, screen.Popup?.Shown);
            Tap(key);
            Assert.Null(screen.Popup);
        }
        Tap(Key.B);
        Tap(Key.C);                                  // from one to the other
        Assert.Equal(BackpackPopup.Tab.Stats, screen.Popup?.Shown);
        Tap(Key.N);
        Assert.Null(screen.Popup);
        Assert.Equal("Here", world.Shown);
        Tap(Key.N);
        Assert.Equal("None", world.Shown);
        Tap(Key.M);
        Assert.Equal("Here", world.Shown);
        Tap(Key.Escape);
        Assert.Equal("None", world.Shown);
        Tap(Key.P);
        Assert.NotEqual(AppRouter.Route.Career, _router.CurrentRoute);
    }

    // ---- the second evening (user, 2026-12-25 after 11 PM): jitter, Escape

    [Fact]
    public void An_enemy_that_walks_does_not_shake()
    {
        var world = Begun();
        var look = (DeepLook)world.Look;
        var foe = world.Game.Spots.First(s => s.Kind == SpotKind.Enemy);
        world.Game.Walker.PutDeep("toaster-peak", foe.X - 800, foe.Z);
        (float Lean, float Up)? was = null;
        double lean = 0, up = 0, walked = 0;
        var from = foe;
        for (int i = 0; i < 120; i++)
        {
            _router!.Tick(1 / 60.0);
            Draw2DSurface.RenderRgba(320, 180, _router.Render);
            var now = world.Game.Spots.First(s => s.Kind == SpotKind.Enemy && s.Number == foe.Number);
            walked += Math.Abs(now.X - from.X) + Math.Abs(now.Z - from.Z);
            from = now;
            var f = look.Figures.First(f => f.Picture is not null && Math.Abs(f.Foot.X - now.X) + Math.Abs(f.Foot.Z - now.Z) < 1);
            if (was is { } b) (lean, up) = (Math.Max(lean, Math.Abs(f.Lean - b.Lean)), Math.Max(up, Math.Abs(f.Foot.Y - b.Up)));
            was = (f.Lean, f.Foot.Y);
        }
        Assert.True(walked > 150, $"it walked only {walked:0}");
        Assert.InRange(lean, 0, .1);           // degrees from one picture to the next
        Assert.InRange(up, 0, .6);
    }

    [Fact]
    public void Everything_moves_as_far_as_the_time_a_picture_took()
    {
        var world = Begun();
        Seen(world);
        var foe = world.Game.Spots.First(s => s.Kind == SpotKind.Enemy);
        WalkSpot Now() => world.Game.Spots.First(s => s.Kind == SpotKind.Enemy && s.Number == foe.Number);
        for (int i = 0; i < 60; i++) _router!.Tick(1 / 60.0);
        double Step(double seconds) { var a = Now(); _router!.Tick(seconds); var b = Now(); return Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z)); }
        double one = Step(1 / 60.0) * 60;
        foreach (double seconds in new[] { .0145, .0189, .0151, 1 / 60.0, .009, .024, .033, .06 }) Assert.InRange(Step(seconds) / seconds, one * .93, one * 1.07);
    }

    [Fact]
    public void Escape_never_leaves_career_mode_by_itself()
    {
        var world = Begun();
        var screen = (CareerScreen)_router!.Current!;
        Seen(world);
        // Also when the keys are with the page and not with the walk, or with nobody.
        foreach (var with in new Element?[] { screen, null })
        {
            _router.Host.SetFocus(with);
            Tap(Key.Escape);
            Assert.Equal(AppRouter.Route.Career, _router.CurrentRoute);
            Assert.Equal(BackpackPopup.Tab.Settings, screen.Popup?.Shown);
            Seen(world);
            _router.Host.SetFocus(with);
            Tap(Key.Escape);
            Assert.Equal(AppRouter.Route.Career, _router.CurrentRoute);
            Assert.Null(screen.Popup);
        }
        // From the shop and from the deck it is the way back to the place.
        world.Use(new WalkSpot(SpotKind.Bazaar, 0, 0, 0));
        Seen(world);
        Assert.True(world.Click("MarketGear"));
        Assert.NotSame(screen, _router.Current);
        Draw2DSurface.RenderRgba(W, H, _router.Render);
        Tap(Key.Escape);
        screen = Assert.IsType<CareerScreen>(_router.Current);
        Draw2DSurface.RenderRgba(W, H, _router.Render);
        Tap(Key.P);
        Assert.IsType<CareerDeckPage>(_router.Current);
        Draw2DSurface.RenderRgba(W, H, _router.Render);
        Tap(Key.Escape);
        Assert.IsType<CareerScreen>(_router.Current);
    }

    [Fact]
    public void The_settings_of_the_backpack_have_the_ways_out()
    {
        var world = Begun();
        Seen(world);
        PaperView Settings()
        {
            Tap(Key.Escape);
            Seen(world);
            var popup = ((CareerScreen)_router!.Current!).Popup!;
            Assert.DoesNotContain("BackpackKeepCopy_On", popup.Laid!.Buttons.Keys);          // career mode has no such copies
            return popup.Laid!;
        }
        Settings().Buttons["BackpackKeepPlaying"].OnKeyDown(new KeyEventArgs(Key.Enter));
        Assert.Null(((CareerScreen)_router!.Current!).Popup);
        Settings().Buttons["BackpackQuitGame"].OnKeyDown(new KeyEventArgs(Key.Enter));
        Assert.True(_router.QuitRequested);
        Settings().Buttons["BackpackQuitMenu"].OnKeyDown(new KeyEventArgs(Key.Enter));
        Assert.IsType<TitleScreen>(_router.Current);
    }

    [Fact]
    public void The_map_shows_the_place_and_all_worlds_but_takes_nobody_there()
    {
        var world = Begun();
        world.OpenMap();
        Seen(world);
        Assert.Contains(world.Kit.Hots, h => h.Id == "MapAll");
        Assert.True(world.Click("MapAll"));
        Seen(world);
        Assert.Contains(world.Kit.Hots, h => h.Id == "Place_square");
        Assert.DoesNotContain(world.Kit.Hots, h => h.Id == "Go");
        Assert.True(world.Click("MapHere"));
        Assert.Equal("Here", world.Shown);
    }

    [Fact]
    public void Through_the_world_door_one_goes_to_another_world()
    {
        var world = Begun();
        Visit(world, "toaster-peak", "world-door");
        var heard = new List<string>();
        world.Once += heard.Add;
        Seen(world);
        Tap(Key.X);
        Assert.Equal("Doors", world.Shown);
        Seen(world);
        Assert.Equal(CareerMap.All.Count, world.Kit.Hots.Count(h => h.Id.StartsWith("World_", StringComparison.Ordinal)));
        Assert.True(world.Click("World_arc-5"));                        // still closed
        Seen(world);
        Tap(Key.X);
        Assert.Equal("toaster-peak", world.Game.World.At);
        Assert.Equal(new[] { "door locked" }, heard);
        Assert.True(world.Click("World_square"));
        Seen(world);
        Tap(Key.X);
        Assert.Equal("square", world.Game.World.At);
        Assert.Equal("None", world.Shown);
        Assert.Equal("world door", heard[^1]);
        // One comes out of the world door of the other place, in its big building (user, 2026-12-25), not in the street.
        Assert.Equal("world-door", world.Game.House?.Home);
        Assert.Equal(SpotKind.Board, world.Game.Near?.Kind);
        Seen(world);
        Assert.Equal("None", world.Shown);                              // the list of the worlds does not open by itself
        // Both world doors stand in a room of the same kind: the camera is behind the wizard from the first picture on, it does not swing round (Clapper, 2026-12-26).
        world.Tick(1.0 / 60);
        Assert.InRange(Math.Abs(Walker.Angle(((DeepLook)world.Look).Turn - world.Game.Feet.Turn)), 0, .01);
        Seen(world);
        Assert.Equal(0, ((DeepLook)world.Look).Named);                  // the world door is behind the camera, its name too
        world.Game.Feet.TurnTo(world.Game.Feet.Turn + 180, 360);
        for (int i = 0; i < 90; i++) world.Tick(1.0 / 60);
        Seen(world);
        Assert.True(((DeepLook)world.Look).Named > 0);                  // CONTROL: whoever turns round sees it
    }

    /// <summary>Puts the wizard into the house of somebody, before them.</summary>
    private void Visit(CareerWorld world, string place, string home)
    {
        if (world.Game.World.At != place)
        {
            Assert.Null(world.Game.Travel(place));
            Outside(world);
        }
        var house = PlaceLayout.Of(place).Things.First(t => t.Home == home);
        world.Game.Walker.PutDeep(place, house.Before(20).X, house.Before(20).Z);
        Assert.True(world.Game.AtDoor);
        world.Game.Pass();
        Assert.NotNull(world.Game.Room);
        Assert.Null(world.Game.Near);
        var who = world.Game.Resident!;
        world.Game.Room!.PutDeep(house.Inside!, who.X - 200, who.Z);
        Seen(world);
    }

    [Fact]
    public void The_trainer_stands_in_the_house_and_teaches_there()
    {
        var world = Begun();
        Visit(world, "square", "trainer-fire");
        Assert.Contains(world.Kit.Hots, h => h.Id == "Spot_Trainer_0");
        Assert.Contains(world.Kit.Hots, h => h.Id == "Use");            // the help of the first seconds makes room for it
        Tap(Key.X);
        Assert.Equal("Trainer", world.Shown);
    }

    [Fact]
    public void Secret_trainers_teach_and_secret_sellers_sell()
    {
        var world = Begun();
        var game = world.Game;
        var pack = game.Pack;
        var card = pack.Spells.First(s => s.VersionOf is not null && s.SchoolId == "fire" && s.Level is >= 1 and <= 60 && s.AllowedInPvE && s.GoesInDecks);
        game.Change(game.Mine with { Trained = game.Mine.Trained.Append(card.VersionOf!).ToArray(), Wizard = game.Mine.Wizard with { Level = 60, Gold = 100000 } });
        world.Use(CareerPeople.In("in-hat", "secret-trainer-1")!);
        Seen(world);
        Assert.True(world.Click($"Learn_{card.Id}"));
        Assert.True(CareerSpells.IsTrained(game.Mine, card.Id));
        world.Use(CareerPeople.In("in-hat", "secret-seller-1")!);
        Seen(world);
        var offer = CareerSecrets.Offers(game.Mine, pack, 1)[0];
        Assert.True(world.Click($"BuyCard_{offer.Slot}"));
        Assert.Equal(1, game.Mine.Cards[offer.Spell.Id]);
    }

    [Fact]
    public void Whoever_stands_between_the_camera_and_the_wizard_is_seen_through()
    {
        // The camera at 0, the wizard 900 away from it.
        double Seen(double x, double z) => DeepLook.Through(0, 0, 900, 0, x, z);
        Assert.InRange(Seen(600, 0), .2, .4);
        Assert.InRange(Seen(600, 60), .2, .4);
        Assert.Equal(1, Seen(900, 0));              // the wizard
        Assert.Equal(1, Seen(1100, 0));             // behind it
        Assert.Equal(1, Seen(600, 300));            // beside the line
        Assert.Equal(0, Seen(280, 0));              // so near that it would fill the picture: the world door behind a wizard that has just come out of it
        double was = Seen(600, 0);
        for (double z = 0; z < 400; z += 5) { Assert.InRange(Math.Abs(Seen(600, z) - was), 0, .08); was = Seen(600, z); }         // never at once
    }

    [Fact]
    public void Everybody_who_sells_or_teaches_has_a_drawing_that_is_no_wizard()
    {
        var homes = CareerMap.All.SelectMany(p => PlaceLayout.Of(p.Id).Things).Select(t => t.Home).OfType<string>().Where(h => h != "world-door").ToArray();
        foreach (var who in homes.Select(h => CareerPeople.Of(h)!).Concat(new[] { SpotKind.Bazaar, SpotKind.Potions, SpotKind.Bets }.Select(k => new WalkSpot(k, 0, 0, 0))))
            Assert.True(ArtBook.Game.Has(WalkLook.PersonOf(who)!), $"{who.Kind} {who.Number} {who.School}");
        Assert.Null(WalkLook.PersonOf(new WalkSpot(SpotKind.Chest, 0, 0, 0)));
    }

    [Fact]
    public void The_test_program_takes_a_copy_of_the_saves_and_leaves_them_as_they_are()
    {
        string from = Path.Combine(_root, "WizardsDuel"), to = Path.Combine(_root, "WizardsDuel 3D test");
        Directory.CreateDirectory(Path.Combine(from, "players", "Sam", "careers"));
        File.WriteAllText(Path.Combine(from, "settings.json"), "{}");
        File.WriteAllText(Path.Combine(from, "players", "Sam", "careers", "1.json"), "one");
        File.WriteAllText(Path.Combine(from, "error.log"), "not needed");
        GlAppPaths.CopyFirst(from, to);
        Assert.Equal("one", File.ReadAllText(Path.Combine(to, "players", "Sam", "careers", "1.json")));
        Assert.True(File.Exists(Path.Combine(to, "settings.json")));
        Assert.False(File.Exists(Path.Combine(to, "error.log")));
        Assert.Equal("one", File.ReadAllText(Path.Combine(from, "players", "Sam", "careers", "1.json")));
        Assert.False(Directory.Exists(to + ".new"));
    }

    [Theory]
    [InlineData(@"D:\dist\WizardsDuel 3D test.exe", true)]
    [InlineData(@"D:\WizardsDuel 3D test\WizardsDuel-0.8.5.2.exe", false)]
    [InlineData("WizardsDuelGL", false)]
    [InlineData(null, false)]
    public void Only_the_test_program_has_saves_of_its_own(string? program, bool own) => Assert.Equal(own, GlAppPaths.IsTest(program));
}
