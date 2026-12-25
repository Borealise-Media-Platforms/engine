// Made of blocks: Coin.blocks.json. The Blocks page writes this file again whenever they change.
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Borealise.Engine;
using Borealise.Engine.Mathematics;

#pragma warning disable CS0162 // blocks under a "stop"

namespace Blocks;

public sealed class Coin : BlockObject
{

    protected override void Begin()
    {
        When1();
    }

    private async void When1()
    {
        var run = Run;
        Effect(GameObject, "Shine", 60f, 0f);
        await Wait(Any(0f, 1f));
        if (run != Run)
        {
            return;
        }

        for (; run == Run; await NextFrame())
        {
            GameObject?.Transform.ScaleTo(115f / 100f, 0.5f);
            await Wait(0.5f);
            if (run != Run)
            {
                return;
            }

            GameObject?.Transform.ScaleTo(100f / 100f, 0.5f);
            await Wait(0.5f);
            if (run != Run)
            {
                return;
            }

        }
        if (run != Run)
        {
            return;
        }

    }
}
