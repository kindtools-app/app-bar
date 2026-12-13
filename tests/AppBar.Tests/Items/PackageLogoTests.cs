using AppBar.Core.Items;

namespace AppBar.Tests.Items;

public class PackageLogoTests
{
    private static readonly string[] PackageAssets =
    [
        "Square44x44Logo.png",
        "Square44x44Logo.scale-200.png",
        "Square44x44Logo.scale-400.png",
        "Square44x44Logo.targetsize-16.png",
        "Square44x44Logo.targetsize-16_altform-unplated.png",
        "Square44x44Logo.targetsize-48_altform-unplated.png",
        "Square44x44Logo.targetsize-48_altform-lightunplated.png",
        "Square44x44Logo.targetsize-256.png",
        "Square44x44Logo.targetsize-256_altform-unplated.png",
        "Square44x44Logo.targetsize-256_altform-lightunplated.png",
        "Square150x150Logo.scale-400.png",
    ];

    [Fact]
    public void Picks_smallest_unplated_target_size_not_smaller_than_needed()
    {
        Assert.Equal("Square44x44Logo.targetsize-256_altform-unplated.png", PackageLogo.Pick(PackageAssets, @"Assets\Square44x44Logo.png", 128));
        Assert.Equal("Square44x44Logo.targetsize-48_altform-unplated.png", PackageLogo.Pick(PackageAssets, @"Assets\Square44x44Logo.png", 40));
    }

    [Fact]
    public void Takes_largest_when_none_is_big_enough()
    {
        Assert.Equal("Square44x44Logo.targetsize-256_altform-unplated.png", PackageLogo.Pick(PackageAssets, "Square44x44Logo.png", 512));
    }

    [Fact]
    public void Contrast_variants_are_skipped()
    {
        string[] files =
        [
            "CalculatorAppList.targetsize-256_altform-unplated_contrast-black.png",
            "CalculatorAppList.targetsize-64_altform-unplated.png",
        ];
        Assert.Equal("CalculatorAppList.targetsize-64_altform-unplated.png", PackageLogo.Pick(files, @"Assets\CalculatorAppList.png", 128));
    }

    [Fact]
    public void Falls_back_to_plain_target_size_then_scale_then_base()
    {
        Assert.Equal("L.targetsize-96.png", PackageLogo.Pick(["L.targetsize-96.png", "L.scale-400.png", "L.png"], "L.png", 128));
        Assert.Equal("L.scale-400.png", PackageLogo.Pick(["L.scale-100.png", "L.scale-400.png", "L.png"], "L.png", 128));
        Assert.Equal("L.png", PackageLogo.Pick(["L.png", "Other.png"], "L.png", 128));
    }

    [Fact]
    public void Matching_ignores_case()
    {
        Assert.Equal("logo.TARGETSIZE-256_ALTFORM-UNPLATED.PNG", PackageLogo.Pick(["logo.TARGETSIZE-256_ALTFORM-UNPLATED.PNG"], "Logo.png", 128));
    }

    [Fact]
    public void Nothing_matching_gives_null()
    {
        Assert.Null(PackageLogo.Pick(["Other.png"], "L.png", 128));
        Assert.Null(PackageLogo.Pick(PackageAssets, "", 128));
    }
}
