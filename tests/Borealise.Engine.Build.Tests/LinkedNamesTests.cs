// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using System.Text;
using Borealise.Engine.GameAssemblies;
using Borealise.Engine.Graphics.Text;
using Borealise.Engine.Mathematics;
using Borealise.Engine.Runtime;
using Borealise.Engine.Scenes;
using Borealise.Engine.UI;
using Borealise.Engine.UI.Widgets;

namespace Borealise.Engine.Build.Tests;

/// <summary>A small game with a button and values chosen in the UI Editor, obfuscated: they still work.</summary>
public sealed class LinkedNamesTests : IDisposable
{
    private const string Code = """
        using Borealise.Engine;

        namespace TestGame;

        public abstract class Creature : Component
        {
            public int Health { get; set; } = 3;

            public void Heal() => Health++;
        }

        [ComponentId("TestGame.Player")]
        public sealed class Player : Creature
        {
            public string Title = "Fox";

            public int Steps { get; private set; }

            public void Restart() => Steps += 10;

            public void NobodyCallsThis() => Steps += 100;
        }
        """;

    private static readonly AssetRef Layout = new(Guid.Parse("e1000000-0000-4000-8000-000000000001"));

    private readonly string _root = Directory.CreateTempSubdirectory("brls-linked-").FullName;

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // a build server may still hold obj/ files
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnObfuscatedGame_HasItsButtonsAndValues(bool ahead)
    {
        foreach (var folder in new[] { "Assets", "Scripts" })
        {
            Directory.CreateDirectory(Path.Combine(_root, folder));
        }

        File.WriteAllText(Path.Combine(_root, "Game.brlsproj"), """{ "schemaVersion": 1, "name": "T", "startupScene": "Main.brls", "scripts": { "project": "Scripts/TestGame.csproj" } }""");
        File.WriteAllText(Path.Combine(_root, "Assets", "Main.brls"), """{ "schemaVersion": 2, "gameObjects": [] }""");
        File.WriteAllText(Path.Combine(_root, "Scripts", "Game.cs"), Code);
        File.WriteAllText(Path.Combine(_root, "Scripts", "TestGame.csproj"), $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net10.0</TargetFramework>
                <Nullable>enable</Nullable>
              </PropertyGroup>
              <ItemGroup>
                <Reference Include="{Path.Combine(AppContext.BaseDirectory, "Borealise.Engine.Scenes.dll")}" Private="false" />
              </ItemGroup>
            </Project>
            """);
        var project = GameProject.Load(_root);
        var build = await ScriptCompiler.BuildAsync(ScriptProject.For(project)!, TestContext.Current.CancellationToken);
        Assert.True(build.Succeeded, string.Join("\n", build.Diagnostics));

        var game = new GameAssemblyHost().Load(build.AssemblyPath!).Code!;
        var registry = UIComponents.Register(ComponentRegistry.CreateDefault());
        Assert.Empty(GameAssemblyHost.Register(registry, null, game));
        File.WriteAllText(Path.Combine(_root, "Assets", "Main.brls"), new SceneSerializer(registry).Serialize(Authored(game.ComponentTypes.Single())));

        var names = LinkedNames.Rules(LinkedNames.Read(project.AssetsDirectory), game.ComponentTypes);
        Assert.Equal(ahead, Works(names: null)); // without them only a build ahead of time, which keeps public names, has them
        Assert.True(Works(names));

        bool Works(IReadOnlyList<Obfuscation.Rules.PreservationRule>? names)
        {
            var folder = Path.Combine(_root, names is null ? "Before" : "After");
            var outcome = GameObfuscation.Protect(build.AssemblyPath!, [AppContext.BaseDirectory, Path.GetDirectoryName(typeof(object).Assembly.Location)!], folder, folder + "Reports",
                new ObfuscationSettings { Seed = "links" }, preserveTypeNames: ahead, renameMemberTypes: ahead ? null : SceneRemapper.SceneDataTypes(game.ComponentTypes), linkedNames: names);
            Assert.True(outcome.Success, string.Join("\n", outcome.Errors));
            var scene = SceneRemapper.Remap(File.ReadAllBytes(Path.Combine(_root, "Assets", "Main.brls")), ahead ? null : outcome.TypeRenames, ahead ? null : SceneRemapper.BuildKeyMap(game.ComponentTypes, outcome.MemberRenames));
            var shipped = new GameAssemblyHost().Load(outcome.ObfuscatedFile);
            Assert.True(shipped.Succeeded, string.Join("\n", shipped.Diagnostics));
            var type = shipped.Code!.ComponentTypes.Single();
            Assert.Equal(ahead, type.GetMethod("NobodyCallsThis") is not null); // the rest is still renamed
            return Plays(Encoding.UTF8.GetString(scene), shipped.Code);
        }
    }

    private static Scene Authored(Type player)
    {
        var scene = new Scene("Main");
        var hero = scene.CreateGameObject("Hero");
        hero.AddComponent(player);
        var screen = scene.CreateGameObject("Hud").AddComponent<UIDocument>();
        screen.Layout = Layout;
        screen.Actions.Add(new UIActionLink { Action = "restart", Does = UIDeed.Call, Target = hero, Method = "Player.Restart" });
        screen.Actions.Add(new UIActionLink { Action = "restart", Does = UIDeed.Call, Target = hero, Method = "Player.Heal" });
        screen.Values.Add(new UIValueLink { Name = "steps", From = hero, Value = "Player.Steps" });
        screen.Values.Add(new UIValueLink { Name = "title", From = hero, Value = "Player.Title" });
        screen.Values.Add(new UIValueLink { Name = "health", From = hero, Value = "Player.Health" });
        return scene;
    }

    private static bool Plays(string json, GameCode code)
    {
        var registry = UIComponents.Register(ComponentRegistry.CreateDefault());
        Assert.Empty(GameAssemblyHost.Register(registry, null, code));
        var scene = new SceneSerializer(registry).Deserialize(json).Scene;
        var layout = new Panel();
        foreach (var name in new[] { "steps", "title", "health" })
        {
            var label = new Label { Name = name, Top = 100 };
            label.DataBindings["text"] = name;
            layout.AddChild(label);
        }

        layout.AddChild(new Button { Text = "Again", Action = "restart", Width = 100, Height = 50 });
        scene.Input = new InputState();
        var system = UISystem.Attach(scene, new UIServices(Font.LoadDefault(), null, _ => Encoding.UTF8.GetBytes(UILayoutSerializer.Save(layout)), null));
        scene.Start();
        for (var i = 0; i < 4; i++)
        {
            scene.Input.SetMousePosition(new Vector2(50f, 25f));
            scene.Input.SetMouseButton(MouseButton.Left, i == 1);
            system.Update(scene.Input, new Vector2(800f, 600f), 1f, 0.016f);
            scene.Update(new Core.Timing.FrameTime(0.016f, 0.016f, i * 0.016f, i * 0.016f, i));
            scene.Input.BeginFrame();
        }

        var root = scene.Find("Hud")!.GetComponent<UIDocument>()!.Root!;
        return (root.Find<Label>("steps")!.Text, root.Find<Label>("title")!.Text, root.Find<Label>("health")!.Text) == ("10", "Fox", "4");
    }
}
