// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using Borealise.Engine.Audio;
using Borealise.Engine.Editor.Shell.Mixing;

namespace Borealise.Engine.Editor.Tests;

public sealed class ShellMixerTests
{
    [Fact]
    public void ThePeakJumpsUpAndFallsAt26DbASecondToTheFloor()
    {
        Assert.Equal(0f, LevelMeter.Falling(-30f, 1f, 0.1f), 3);
        Assert.Equal(-12.6f, LevelMeter.Falling(-10f, 0f, 0.1f), 3);
        Assert.Equal(LevelMeter.MinDb, LevelMeter.Falling(-59f, 0f, 1f));
    }

    [Fact]
    public void TheScaleRunsFromMinus60ToPlus6()
    {
        Assert.Equal(0f, LevelMeter.Fraction(-80f));
        Assert.Equal(1f, LevelMeter.Fraction(6f));
        Assert.Equal(60f / 66f, LevelMeter.Fraction(0f), 4);
    }

    [Fact]
    public void LogarithmicParametersRoundTripThroughTheSlider()
    {
        var cutoff = new AudioEffectParameter("cutoff", "Cutoff", 20f, 20000f, 1000f, "Hz", Logarithmic: true);
        Assert.Equal(3, EffectSlot.ToSlider(cutoff, 1000f), 4);
        Assert.Equal(1000f, EffectSlot.FromSlider(cutoff, 3), 1);
        Assert.Equal(20000f, EffectSlot.FromSlider(cutoff, 9)); // clamped
        var mix = new AudioEffectParameter("mix", "Mix", 0f, 1f, 0.5f);
        Assert.Equal(0.25f, EffectSlot.FromSlider(mix, 0.25), 4);
    }

    [Fact]
    public void TheStripsAreRebuiltWhenGroupsOrEffectsChangeButNotForVolume()
    {
        var mixer = new AudioMixer { Groups = [new AudioMixerGroup { Name = "Music" }] };
        var before = MixerView.Layout(mixer);
        mixer.Groups[0].Volume = 0.5f;
        Assert.Equal(before, MixerView.Layout(mixer));
        mixer.MasterEffects.Add(AudioEffects.All[0].CreateSettings());
        Assert.NotEqual(before, MixerView.Layout(mixer));
    }
}
