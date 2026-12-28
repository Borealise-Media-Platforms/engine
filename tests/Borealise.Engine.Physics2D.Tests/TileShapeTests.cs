// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-28.

using Borealise.Engine.Mathematics;
using Borealise.Engine.Scenes;
using Borealise.Engine.Serialization;
using Xunit;

namespace Borealise.Engine.Physics2D.Tests;

/// <summary>Tiles that are solid in part, from a tile set.</summary>
public sealed class TileShapeTests
{
    private const int Full = 0, SlopeUp = 1, SlopeDown = 2, Half = 3, Open = 4, Bent = 5, Post = 6;

    private sealed class Files(string text) : ITextAssetReader
    {
        public int Revision { get; private set; }

        public void Write(string changed) => (text, Revision) = (changed, Revision + 1);

        public string ReadText(AssetRef asset, string assetType) => assetType == AssetTypes.TileSet ? text : throw new InvalidOperationException("not a tile set");
    }

    private static (Scene Scene, Tilemap Map, TilemapCollider2D Collider) Level(params TileCell[] cells)
    {
        var set = new TileSet
        {
            Tiles =
            [
                new() { Tile = SlopeUp, Shape = TileShape.SlopeUp, Tags = ["grass"] },
                new() { Tile = SlopeDown, Shape = TileShape.SlopeDown },
                new() { Tile = Half, Shape = TileShape.Bottom, Tags = ["ice", "Cold"] },
                new() { Tile = Open, Shape = TileShape.None },
                new() { Tile = Bent, Shape = TileShape.Polygon, Points = [new(0, 0), new(0, 1), new(0.25f, 1), new(0.25f, 0.25f), new(1, 0.25f), new(1, 0)] },
                new() { Tile = Post, Shape = TileShape.Polygon, Points = [new(0, 0), new(0.1f, 0), new(0.1f, 0.1f), new(0, 0.1f)] },
            ],
        };
        var scene = new Scene { RethrowScriptExceptions = true, TextAssets = new Files(set.Serialize()) };
        var map = scene.CreateGameObject("Level").AddComponent<Tilemap>();
        map.TileSet = new AssetRef(Guid.NewGuid());
        map.Cells = cells;
        var collider = map.GameObject.AddComponent<TilemapCollider2D>();
        collider.Friction = 0f;
        return (scene, map, collider);
    }

    private static Rigidbody2D Ball(Scene scene, float x, float y, bool box = false)
    {
        var ball = scene.CreateGameObject("Ball");
        ball.Transform.Position = new Vector2(x, y);
        if (box)
        {
            ball.AddComponent<BoxCollider2D>().Size = new Vector2(0.5f, 0.5f);
        }
        else
        {
            ball.AddComponent<CircleCollider2D>().Radius = 0.25f;
        }

        ball.GetComponent<Collider2D>()!.Friction = 0f;
        var body = ball.AddComponent<Rigidbody2D>();
        body.FixedRotation = true;
        return body;
    }

    private static void Run(Scene scene, int steps, Action? each = null)
    {
        for (var i = 0; i < steps; i++)
        {
            scene.FixedUpdate(1f / 60f);
            each?.Invoke();
        }
    }

    [Fact]
    public void ATileSetChangedDuringPlay_ReachesTheCollider()
    {
        var (scene, map, _) = Level(new TileCell(0, 0, Full));
        var ball = Ball(scene, 0.5f, 1.3f);
        scene.Start();
        Run(scene, 60);
        Assert.Equal(1.25f, ball.Transform.Position.Y, 0.05f);

        var files = (Files)scene.TextAssets!;
        files.Write(map.Tiles.Serialize()); // something else changed: nothing here is another one
        var same = map.Tiles;
        files.Write(new TileSet { Tiles = [new() { Tile = Full, Shape = TileShape.Bottom }] }.Serialize());
        Assert.NotSame(same, map.Tiles);
        Run(scene, 60);
        Assert.Equal(0.75f, ball.Transform.Position.Y, 0.05f);
    }

    [Fact]
    public void Neighbours_BecomeOneOutline_WithoutTheLinesBetweenThem()
    {
        var hill = Level(new(0, 0, Full), new(1, 0, SlopeUp), new(2, 0, Full), new(3, 0, SlopeDown), new(4, 0, Open));
        var loops = hill.Collider.Outlines();
        Assert.Equal(2, loops.Count); // the first tile and the hill meet in one point
        Assert.Equal([new(1, 0), new(2, 1), new(3, 1), new(4, 0)], loops.Single(l => l.Contains(new Vector2(4, 0))).OrderBy(p => p.X));

        // half a side is shared: the other half stays
        var step = Assert.Single(Level(new(0, 0, Full), new(1, 0, Half)).Collider.Outlines());
        Assert.Equal(6, step.Count);
        Assert.Contains(new Vector2(1f, 0.5f), step);
        Assert.Contains(new Vector2(2f, 0.5f), step);
        Assert.Equal([(0, 0, 1)], Level(new(0, 0, Full), new(1, 0, Half)).Collider.SolidRuns());
        Assert.Empty(Level(new TileCell(0, 0, Open)).Collider.Outlines());
    }

    [Fact]
    public void ATileOfTwoPosts_IsSolidInBoth_AndABallFallsBetweenThem()
    {
        var (scene, map, collider) = Level(new TileCell(0, 0, Full));
        var set = new TileSet
        {
            Tiles = [new() { Tile = Post, Shape = TileShape.Polygon, Points = [new(0, 0), new(0.2f, 0), new(0.2f, 1), new(0, 1)], More = [[new(0.8f, 0), new(1, 0), new(1, 1), new(0.8f, 1)]] }],
        };
        scene.TextAssets = new Files(set.Serialize());
        map.TileSet = new AssetRef(Guid.NewGuid());
        map.Cells = [new(0, 0, Post)];
        Assert.Equal(2, collider.Outlines().Count);
        Assert.Equal(2, collider.ShapesAt(0, 0).Count());
        var ball = Ball(scene, 0.5f, 2f);
        var onPost = Ball(scene, 0.1f, 3f, box: true);
        scene.Start();
        Run(scene, 90);
        Assert.True(ball.Transform.Position.Y < -0.5f, $"{ball.Transform.Position}");
        Assert.Equal(1.25f, onPost.Transform.Position.Y, 1);
    }

    [Fact]
    public void Shapes_TurnWithTheTile()
    {
        var (_, _, collider) = Level(new(0, 0, SlopeUp) { Turn = TileTurn.FlipX }, new(1, 0, Half) { Turn = TileTurn.Clockwise }, new(2, 0, Half) { Turn = TileTurn.Half });
        Assert.Equal([new(0, 0), new(0, 1), new(1, 0)], collider.ShapeAt(0, 0).OrderBy(p => p.X).ThenBy(p => p.Y));
        Assert.All(collider.ShapeAt(1, 0), p => Assert.True(p.X <= 0.5f)); // its floor is on the left now
        Assert.All(collider.ShapeAt(2, 0), p => Assert.True(p.Y >= 0.5f));
        Assert.Empty(collider.ShapeAt(9, 9));
    }

    [Fact]
    public void ABall_RunsUpASlopeAndOverTheTop_WithoutASnag()
    {
        var cells = Enumerable.Range(-6, 6).Select(x => new TileCell(x, -1, Full)).Append(new(0, 0, SlopeUp)).Append(new(1, 1, SlopeUp)).Concat(Enumerable.Range(0, 12).Select(x => new TileCell(x, -1, Full)))
            .Concat(Enumerable.Range(1, 11).Select(x => new TileCell(x, 0, Full))).Concat(Enumerable.Range(2, 10).Select(x => new TileCell(x, 1, Full)));
        var (scene, _, _) = Level([.. cells]);
        var ball = Ball(scene, -4f, 0.26f);
        scene.Start();
        Run(scene, 240, () => ball.Velocity = new Vector2(3f, ball.Velocity.Y));
        Assert.True(ball.GameObject.Transform.Position.X > 5f, $"it stopped at {ball.GameObject.Transform.Position}");
        Assert.Equal(2.25f, ball.GameObject.Transform.Position.Y, 0.05f);
    }

    [Fact]
    public void Things_LieOnHalfTilesAndBentOnes_AlsoAsTriggersAndLooseBodies()
    {
        var (scene, _, _) = Level(new(0, 0, Half), new(3, 0, Bent), new(6, 0, Open));
        var (onHalf, inBend, through) = (Ball(scene, 0.5f, 2f, box: true), Ball(scene, 3.65f, 2f), Ball(scene, 6.5f, 2f));
        scene.Start();
        Run(scene, 150);
        Assert.Equal(0.75f, onHalf.GameObject.Transform.Position.Y, 0.05f);
        Assert.Equal(0.5f, inBend.GameObject.Transform.Position.Y, 0.05f);
        Assert.True(through.GameObject.Transform.Position.Y < -2f);

        var loose = Level(new(0, 0, Bent), new(1, 0, SlopeUp));
        loose.Map.GameObject.AddComponent<Rigidbody2D>(); // falls: made of parts with a weight
        loose.Scene.Start();
        Run(loose.Scene, 30);
        Assert.True(loose.Map.Transform.Position.Y < -0.5f);
    }

    [Fact]
    public void TheTileUnderAContactOrARay_TellsItsTags()
    {
        var (scene, map, _) = Level(new(0, 0, Half), new(1, 0, Full));
        var ball = Ball(scene, 0.5f, 1f, box: true);
        var heard = ball.GameObject.AddComponent<Listener>();
        scene.Start();
        Run(scene, 60);
        var touched = Assert.Single(heard.Touched);
        Assert.Equal((0, 0, Half), (touched.Tile!.Value.X, touched.Tile.Value.Y, touched.Tile.Value.Tile));
        Assert.True(touched.HasTag("ICE") && touched.HasTag("cold") && !touched.HasTag("grass"));

        var hit = PhysicsWorld2D.For(scene).Raycast(new Vector2(1.5f, 3f), new Vector2(0f, -1f), 10f)!;
        Assert.Equal(new TileCell(1, 0, Full), hit.Tile);
        Assert.False(hit.HasTag("ice"));
        Assert.True(map.HasTag(new Vector2(0.2f, 0.2f), "ice"));
        Assert.False(map.HasTag(new Vector2(5f, 5f), "ice"));
    }

    [ComponentId("Test.Listener")]
    private sealed class Listener : Component, ICollisionHandler2D
    {
        public List<Collision2D> Touched { get; } = [];

        public void OnCollisionEnter2D(Collision2D collision) => Touched.Add(collision);
    }

    [Fact]
    public void AnAgent_WalksThroughOpenTiles_PastSmallOnes_AndAroundSlopes()
    {
        Assert.Equal(1, Ways(Open)); // straight on
        Assert.Equal(1, Ways(Post));
        Assert.True(Ways(SlopeUp) > 1);
        Assert.True(Ways(Full) > 1);

        static int Ways(int tile)
        {
            var (scene, _, _) = Level(new TileCell(3, 0, tile));
            var agent = scene.CreateGameObject("Agent");
            agent.Transform.Position = new Vector2(0.5f, 0.5f);
            var walker = agent.AddComponent<Agent2D>();
            scene.Start();
            Assert.True(walker.GoTo(new Vector2(6.5f, 0.5f)));
            return walker.Way.Count;
        }
    }
}
