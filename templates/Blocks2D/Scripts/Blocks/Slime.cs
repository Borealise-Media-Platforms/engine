// Made of blocks: Slime.blocks.json. The Blocks page writes this file again whenever they change.
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Borealise.Engine;
using Borealise.Engine.Mathematics;

#pragma warning disable CS0162 // blocks under a "stop"

namespace Blocks;

public sealed class Slime : BlockObject
{
    public float MyHome;

    protected override void Begin()
    {
        When1();
    }

    private async void When1()
    {
        var run = Run;
        MyHome = X(GameObject);
        for (; run == Run; await NextFrame())
        {
            Flip(GameObject, true);
            await Glide(GameObject, (MyHome - 1.5f), Y(GameObject), 2f);
            if (run != Run)
            {
                return;
            }

            Flip(GameObject, false);
            await Glide(GameObject, (MyHome + 1.5f), Y(GameObject), 2f);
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
