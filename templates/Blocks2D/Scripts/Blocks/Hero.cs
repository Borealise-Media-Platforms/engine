// Made of blocks: Hero.blocks.json. The Blocks page writes this file again whenever they change.
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Borealise.Engine;
using Borealise.Engine.Mathematics;

#pragma warning disable CS0162 // blocks under a "stop"

namespace Blocks;

public sealed class Hero : BlockObject
{
    public float MyStartX;
    public float MyStartY;

    protected override void Begin()
    {
        When1();
    }

    protected override void Frame()
    {
        When9();
        if (KeyDown("Space"))
        {
            When14();
        }

        if (Became(24, (Steer("Horizontal") < -0.1f)))
        {
            When21();
        }

        if (Became(29, (Steer("Horizontal") > 0.1f)))
        {
            When26();
        }

        if (Became(34, (OnGround(GameObject) && (MathF.Abs((Body(GameObject)?.Velocity.X ?? 0f)) > 0.5f))))
        {
            When31();
        }

        if (Became(42, (OnGround(GameObject) && !(MathF.Abs((Body(GameObject)?.Velocity.X ?? 0f)) > 0.5f))))
        {
            When39();
        }

        if (Became(50, !OnGround(GameObject)))
        {
            When47();
        }

        if (Became(79, (Y(GameObject) < -8f)))
        {
            When77();
        }

    }

    protected override void Touched(GameObject other)
    {
        if (Called(other, "Coin"))
        {
            When53(other);
        }

        if (Called(other, "Slime"))
        {
            When59(other);
        }

        if (Called(other, "Spikes"))
        {
            When74(other);
        }

    }

    protected override void Heard(string message, GameObject? sender)
    {
        if (message == "ouch")
        {
            When82(sender);
        }

    }

    private void When1()
    {
        Set("points", 0f);
        Set("lives", 3f);
        MyStartX = X(GameObject);
        MyStartY = Y(GameObject);
    }

    private void When9()
    {
        Speed(GameObject, (Steer("Horizontal") * 6f), null);
    }

    private void When14()
    {
        if (OnGround(GameObject))
        {
            Speed(GameObject, null, 13f);
            Sound("dd99b1d2-9bc0-5399-b5d6-c03cc98bc207", 70f);
        }

    }

    private void When21()
    {
        Flip(GameObject, true);
    }

    private void When26()
    {
        Flip(GameObject, false);
    }

    private void When31()
    {
        Animate(GameObject, "1648c5a7-bd0e-5161-bb9a-ace5af009f5a");
    }

    private void When39()
    {
        Animate(GameObject, "52e1bf9f-cac2-55b0-9845-19c6a72ac282");
    }

    private void When47()
    {
        Animate(GameObject, "c1b67922-d99d-5b09-a952-e567a75bdd87");
    }

    private void When53(GameObject? other)
    {
        Remove(other);
        Set("points", Get("points") + 10f);
        Sound("1ed43b46-0581-5bf0-8740-630ceab29222", 70f);
    }

    private void When59(GameObject? other)
    {
        if ((Y(GameObject) > (Y(other) + 0.3f)))
        {
            Remove(other);
            Set("points", Get("points") + 50f);
            Speed(GameObject, null, 9f);
            Sound("38d5e62b-1051-5090-9a15-3ea9185eb787", 70f);
        }
        else
        {
            Effect(other, "Outline", 100f, 0f);
            Send("ouch");
        }

    }

    private void When74(GameObject? other)
    {
        Send("ouch");
    }

    private void When77()
    {
        Send("ouch");
    }

    private void When82(GameObject? other)
    {
        Set("lives", Get("lives") + -1f);
        Sound("219e7e61-0e1b-5af8-91f7-020e1873968d", 70f);
        CameraFollow2D.Shake(40f / 100f);
        Effect(GameObject, "Tint", 100f, 0f);
        Effect(GameObject, "Tint", 0f, 1f);
        Place(GameObject, MyStartX, MyStartY);
        Speed(GameObject, null, 0f);
        if ((Get("lives") < 1f))
        {
            Scene("08b54b40-c694-5713-8242-7b923a7b9b29");
        }

    }
}
