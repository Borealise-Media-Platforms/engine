// Made of blocks: Flag.blocks.json. The Blocks page writes this file again whenever they change.
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Borealise.Engine;
using Borealise.Engine.Mathematics;

#pragma warning disable CS0162 // blocks under a "stop"

namespace Blocks;

public sealed class Flag : BlockObject
{

    protected override void Begin()
    {
        When1();
    }

    protected override void Frame()
    {
        When7();
    }

    protected override void Touched(GameObject other)
    {
        if (Called(other, "Player"))
        {
            When14(other);
        }

    }

    private async void When1()
    {
        var run = Run;
        Recall("best");
        Write("middle", "Arrows and Space. Get to the flag!", 36f);
        await Wait(3f);
        if (run != Run)
        {
            return;
        }

        Write("middle", "", 36f);
    }

    private void When7()
    {
        Write("top left", ("Points " + Str(Get("points")) + "    Lives " + Str(Get("lives"))), 28f);
        Write("top right", ("Best " + Str(Get("best"))), 28f);
    }

    private async void When14(GameObject? other)
    {
        var run = Run;
        Sound("a9493adf-008a-546b-9168-3f76f5dd5457", 70f);
        Effect(other, "Rainbow", 100f, 0f);
        if ((Get("points") > Get("best")))
        {
            Set("best", Get("points"));
            Keep("best");
        }

        Write("middle", ("You did it! " + Str(Get("points")) + " points"), 44f);
        await Wait(3f);
        if (run != Run)
        {
            return;
        }

        Scene("08b54b40-c694-5713-8242-7b923a7b9b29");
    }
}
