using DisplayTool.Services;

namespace DisplayTool.Tests;

public class ColorMathTests
{
    [Fact]
    public void NeutralSettingsGiveALinearRamp()
    {
        ushort[] ramp = GammaRampService.Build(ColorSettings.Neutral);

        Assert.Equal(768, ramp.Length);
        for (int i = 0; i < 256; i++)
        {
            ushort expected = (ushort)Math.Round(i / 255.0 * 65535);
            Assert.Equal(expected, ramp[i]);
            Assert.Equal(expected, ramp[256 + i]);
            Assert.Equal(expected, ramp[512 + i]);
        }
    }

    [Fact]
    public void RampIsMonotonicAndStartsAtBlackForTypicalSettings()
    {
        var settings = new ColorSettings { Gamma = 1.4, Brightness = 1.1, Contrast = 1.0 };
        ushort[] ramp = GammaRampService.Build(settings);

        Assert.Equal(0, ramp[0]);
        for (int i = 1; i < 256; i++) Assert.True(ramp[i] >= ramp[i - 1]);
    }

    [Fact]
    public void HigherGammaBrightensShadows()
    {
        ushort[] normal = GammaRampService.Build(ColorSettings.Neutral);
        ushort[] boosted = GammaRampService.Build(new ColorSettings { Gamma = 1.6 });

        Assert.True(boosted[40] > normal[40]);
        Assert.Equal(normal[255], boosted[255]);
    }

    [Fact]
    public void WarmTemperatureDimsBlueButNotRed()
    {
        ushort[] ramp = GammaRampService.Build(new ColorSettings { Temperature = 100 });

        Assert.Equal(65535, ramp[255]);         // red top unchanged
        Assert.True(ramp[512 + 255] < 50000);   // blue top reduced
    }

    [Fact]
    public void SettingsOutsideTheRangeAreClamped()
    {
        var wild = new ColorSettings { Gamma = 9, Brightness = -2, Saturation = 50, Temperature = 500 }.Clamped();

        Assert.Equal(ColorSettings.MaxGamma, wild.Gamma);
        Assert.Equal(ColorSettings.MinBrightness, wild.Brightness);
        Assert.Equal(ColorSettings.MaxSaturation, wild.Saturation);
        Assert.Equal(ColorSettings.MaxTemperature, wild.Temperature);
    }

    [Fact]
    public void SaturationOfOneIsTheIdentityMatrix()
    {
        float[] m = ScreenEffectService.BuildSaturationMatrix(1.0);

        for (int row = 0; row < 5; row++)
        for (int col = 0; col < 5; col++)
            Assert.Equal(row == col ? 1f : 0f, m[row * 5 + col], 5);
    }

    [Fact]
    public void SaturationOfZeroMakesEveryChannelEqualToLuminance()
    {
        float[] m = ScreenEffectService.BuildSaturationMatrix(0.0);

        // Pure red input (1,0,0) must come out grey: r == g == b.
        Assert.Equal(m[0], m[1], 5);
        Assert.Equal(m[0], m[2], 5);
        // Each output column of the color part sums to 1, so white stays white.
        for (int col = 0; col < 3; col++)
            Assert.Equal(1f, m[col] + m[5 + col] + m[10 + col], 5);
    }

    [Fact]
    public void BlacksLiftOrCrushTheDarkEnd()
    {
        ushort[] lifted = GammaRampService.Build(new ColorSettings { Blacks = 60 });
        ushort[] crushed = GammaRampService.Build(new ColorSettings { Blacks = -60 });
        ushort[] normal = GammaRampService.Build(ColorSettings.Neutral);

        Assert.True(lifted[0] > 0);
        Assert.True(crushed[20] < normal[20]);
        Assert.Equal(normal[255], lifted[255]); // white end untouched
    }

    [Fact]
    public void WhitesAndHighlightsMoveTheBrightEnd()
    {
        ushort[] normal = GammaRampService.Build(ColorSettings.Neutral);
        ushort[] dimWhites = GammaRampService.Build(new ColorSettings { Whites = -80 });
        ushort[] brightHighlights = GammaRampService.Build(new ColorSettings { Highlights = 80 });

        Assert.True(dimWhites[255] < normal[255]);
        Assert.True(brightHighlights[184] > normal[184]);
        Assert.InRange(brightHighlights[10] - normal[10], -300, 300); // shadows barely move
    }

    [Fact]
    public void ShadowsMoveTheLowerMidtones()
    {
        ushort[] normal = GammaRampService.Build(ColorSettings.Neutral);
        ushort[] raised = GammaRampService.Build(new ColorSettings { Shadows = 80 });

        Assert.True(raised[70] > normal[70]);
    }

    [Fact]
    public void ShadowTintColorsDarkTonesMoreThanBrightOnes()
    {
        // Hue 240 = blue.
        ushort[] ramp = GammaRampService.Build(new ColorSettings { ShadowTintHue = 240, ShadowTintAmount = 100 });

        int darkShift = ramp[512 + 40] - ramp[40];
        int brightShift = ramp[512 + 230] - ramp[230];
        Assert.True(darkShift > 0);
        Assert.True(darkShift > brightShift);
    }

    [Fact]
    public void HighlightTintColorsBrightTones()
    {
        // Hue 30 = orange: more red than blue in the highlights.
        ushort[] ramp = GammaRampService.Build(new ColorSettings { HighlightTintHue = 30, HighlightTintAmount = 100 });

        Assert.True(ramp[220] > ramp[512 + 220]);
    }

    [Fact]
    public void EveryChannelStaysMonotonicWithStrongSettings()
    {
        var extreme = new ColorSettings
        {
            Gamma = 2.2, Contrast = 1.5, Blacks = -100, Shadows = 100, Highlights = -100, Whites = 100,
            ShadowTintHue = 300, ShadowTintAmount = 100, HighlightTintHue = 120, HighlightTintAmount = 100,
        };
        ushort[] ramp = GammaRampService.Build(extreme);

        for (int channel = 0; channel < 3; channel++)
        for (int i = 1; i < 256; i++)
            Assert.True(ramp[channel * 256 + i] >= ramp[channel * 256 + i - 1]);
    }

    [Fact]
    public void DarkBoostBrightensShadowsAndLeavesNeutralAlone()
    {
        var boosted = DarkBoost.Apply(ColorSettings.Neutral, 100);
        ushort[] normal = GammaRampService.Build(ColorSettings.Neutral);
        ushort[] ramp = GammaRampService.Build(boosted);

        Assert.True(ramp[30] > normal[30] * 1.5);
        Assert.Equal(ColorSettings.Neutral, DarkBoost.Apply(ColorSettings.Neutral, 0));
    }

    [Theory]
    [InlineData("Ctrl+Alt+F9")]
    [InlineData("Ctrl+Shift+Z")]
    [InlineData("Mouse5")]
    [InlineData("Alt+Mouse4")]
    [InlineData("F7")]
    public void KeyBindingsRoundTripThroughText(string text)
    {
        var binding = KeyBinding.Parse(text);

        Assert.NotNull(binding);
        Assert.Equal(text, binding!.ToString());
    }

    [Fact]
    public void UnknownKeyBindingTextIsRejected()
    {
        Assert.Null(KeyBinding.Parse("Ctrl+Banana"));
        Assert.Null(KeyBinding.Parse(""));
    }

    [Fact]
    public void RampNeutralCheckIgnoresSaturation()
    {
        Assert.True(new ColorSettings { Saturation = 2.0 }.IsRampNeutral());
        Assert.False(new ColorSettings { Gamma = 1.2 }.IsRampNeutral());
    }
}
