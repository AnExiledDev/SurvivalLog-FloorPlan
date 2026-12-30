using System;
using System.Collections.Generic;
using FloorPlan.Core;
using Xunit;

namespace FloorPlan.Tests;

/// <summary>
/// Another mod hands over a piece and gets a spot for each click. It always hears once when the placing is over, so its
/// screen never waits for a piece that is gone.
/// </summary>
public class HandoffTests
{
    private readonly Handoff _handoff = new();
    private readonly List<string> _heard = new();

    private HandedPiece Piece(int id, Func<string, bool> place) => new(id, place, () => _heard.Add($"ended {id}"));

    [Fact]
    public void A_placed_piece_stays_in_the_hand_for_the_next_one()
    {
        _handoff.Begin(Piece(7, spot => { _heard.Add(spot); return true; }));

        Assert.True(_handoff.Place("a"));
        Assert.True(_handoff.Place("b"));
        Assert.Equal(7, _handoff.Piece?.FurnitureId);
        Assert.Equal(new[] { "a", "b" }, _heard);
    }

    [Fact]
    public void A_refused_spot_keeps_the_piece_in_the_hand()
    {
        _handoff.Begin(Piece(7, _ => false));

        Assert.False(_handoff.Place("a"));
        Assert.NotNull(_handoff.Piece);
        Assert.Empty(_heard);
    }

    [Fact]
    public void The_other_mod_can_stop_while_it_places_the_last_one()
    {
        _handoff.Begin(Piece(7, _ => { _handoff.End(); return true; }));

        Assert.True(_handoff.Place("a"));
        Assert.Null(_handoff.Piece);
        Assert.Equal(new[] { "ended 7" }, _heard);
    }

    [Fact]
    public void An_error_in_the_other_mod_ends_the_placing()
    {
        _handoff.Begin(Piece(7, _ => throw new InvalidOperationException("no")));

        Assert.Throws<InvalidOperationException>(() => _handoff.Place("a"));
        Assert.Null(_handoff.Piece);
        Assert.Equal(new[] { "ended 7" }, _heard);
    }

    [Fact]
    public void A_second_piece_ends_the_first()
    {
        _handoff.Begin(Piece(7, _ => true));
        _handoff.Begin(Piece(8, _ => true));

        Assert.Equal(new[] { "ended 7" }, _heard);
        Assert.Equal(8, _handoff.Piece?.FurnitureId);
    }

    [Fact]
    public void Ending_twice_is_heard_once_and_nothing_is_placed_after()
    {
        _handoff.Begin(Piece(7, _ => true));
        _handoff.End();
        _handoff.End();

        Assert.False(_handoff.Place("a"));
        Assert.Equal(new[] { "ended 7" }, _heard);
    }
}
