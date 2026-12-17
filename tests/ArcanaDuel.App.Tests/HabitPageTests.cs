using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Tests;

/// <summary>Task 2.3, the WPF player page: "What Hard knows about you" says in plain words what Hard has learned of this player, and "Forget me" clears it.
/// Each test has its CONTROL (a page made without a store, a player Hard knows nothing about).</summary>
public sealed class HabitPageTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "wizardsduel-habitpage-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true); }

    private static Player Fresh() => new("RoosterCat", DateTime.UtcNow, Array.Empty<DuelRecord>());

    private static HabitCounts Fight() => new(10, 6, 18, 2, 1, 1, new Dictionary<string, int> { ["storm"] = 4, ["fire"] = 2 });

    [Fact]
    public void The_page_says_what_Hard_knows_and_Forget_me_clears_it()
    {
        Sta.Run(() =>
        {
            var store = new HabitStore(_folder);
            store.Merge("RoosterCat", Fight());
            var page = new StatsPage(Fresh(), SampleContent.StarterPack.Spells, store);
            Sta.Layout(page, 1280, 720);

            Assert.Contains(Sta.Descendants(page).OfType<TextBlock>(), t => t.Text == HabitWords.Heading);
            var forget = Assert.IsType<ActionButton>(page.ForgetButton);
            Assert.Equal(HabitWords.ForgetLabel, forget.Content);
            Assert.Contains(forget, Sta.Descendants(page));
            Assert.Equal(new[]
            {
                "Learned from 1 fight against Hard.",
                "You attack most with: Storm, Fire.",
                "You usually hit with about 3.0 pips.",
                "Of your casts, 20% are shields, 10% heals and 10% blades.",
            }, page.HabitLines);

            forget.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.Null(store.Find("RoosterCat"));                                        // the record is gone from the disk
            Assert.Single(page.HabitLines);
            Assert.StartsWith("Hard has not learned anything about you yet", page.HabitLines[0]);
            Assert.Empty(Directory.GetFiles(_folder, "habit-*.json"));
        });
    }

    [Fact]
    public void A_player_Hard_knows_nothing_about_sees_that_and_a_page_without_a_store_has_no_such_panel()
    {
        Sta.Run(() =>
        {
            var page = new StatsPage(Fresh(), SampleContent.StarterPack.Spells, new HabitStore(_folder));
            Sta.Layout(page, 1280, 720);
            Assert.StartsWith("Hard has not learned anything", Assert.Single(page.HabitLines));
            Assert.NotNull(page.ForgetButton);

            var without = new StatsPage(Fresh(), SampleContent.StarterPack.Spells);        // the control: as before
            Sta.Layout(without, 1280, 720);
            Assert.Null(without.ForgetButton);
            Assert.Empty(without.HabitLines);
            Assert.DoesNotContain(Sta.Descendants(without).OfType<TextBlock>(), t => t.Text == HabitWords.Heading);
        });
    }
}
