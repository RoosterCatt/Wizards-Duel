using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.Play.Careers;
using ArcanaDuel.Play.Sound;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>What the wizard hears in a place in three dimensions: the ground under the feet and everything that stands within <see cref="WalkSounds.Farthest"/>.</summary>
internal sealed class WalkEars
{
    private readonly List<WalkSource> _near = new();
    private string _place = "";
    private double _x, _z;
    private DateTime _at;

    public WalkHeard Of(CareerGame game, DeepLook? look)
    {
        var me = game.Feet;
        string place = me == game.Walker ? game.World.At : me.Place;
        var laid = PlaceLayout.Of(place);
        if (place != _place || Math.Abs(me.X - _x) + Math.Abs(me.Z - _z) > 150 || (DateTime.UtcNow - _at).TotalSeconds > .5)
        {
            (_place, _x, _z, _at) = (place, me.X, me.Z, DateTime.UtcNow);
            _near.Clear();
            void Put(string kind, double x, double z)
            {
                double dx = x - me.X, dz = z - me.Z;
                if (dx * dx + dz * dz < WalkSounds.Farthest * WalkSounds.Farthest) _near.Add(new WalkSource(kind, x, z));
            }
            foreach (var t in laid.Things) Put(t.Name, t.X, t.Z);
            if (!CareerWalk.IsRoom(place)) foreach (var s in game.Spots.Where(s => CareerWalk.IsThere(game.World, game.Mine, s))) Put(s.Kind.ToString(), s.X, s.Z);
            foreach (var f in game.Running.Where(f => f.Place == place)) Put("fight", f.X, f.Z);
        }
        return new WalkHeard(place, laid.GroundAt(me.X, me.Z), me.X, me.Z, look?.Turn ?? me.Turn, me.Way, me.Walks, _near);
    }
}
