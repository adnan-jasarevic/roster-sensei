using RosterSensei.Application.Common;

namespace RosterSensei.Tests;

// Names teammates see: accent marks are kept, but "zalgo" text can't stack marks over the page.
public class DisplayNameTests
{
    private static readonly string Zalgo = "Z" + string.Concat(Enumerable.Repeat("\u0300\u0301\u0302\u0303\u0304", 20)) + "algo";

    [Fact]
    public void Stacked_marks_are_cut_to_a_few_per_letter()
    {
        Assert.Equal("Z\u0300\u0301\u0302algo", DisplayName.Clean(Zalgo));
        Assert.Equal("Z\u0300\u0301\u0302algo", DisplayName.LimitStackedMarks(Zalgo));
        Assert.True(DisplayName.HasStackedMarks(Zalgo));
    }

    [Theory]
    [InlineData("Nguye\u0302\u0303n")]
    [InlineData("กิ่งไม้")]
    [InlineData("Ünïcödé")]
    public void Real_accents_are_left_alone(string name)
    {
        Assert.False(DisplayName.HasStackedMarks(name));
        Assert.Equal(name, DisplayName.Clean(name));
        Assert.Same(name, DisplayName.LimitStackedMarks(name));
    }

    [Fact]
    public void A_zalgo_Steam_name_becomes_a_readable_display_name()
    {
        Assert.Equal("Z\u0300\u0301\u0302algo", DisplayName.FromSteamName(Zalgo));
    }
}
