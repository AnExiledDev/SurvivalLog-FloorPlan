using ExiledToolkit.Kit;
using FloorPlan.Core;
using Xunit;

namespace FloorPlan.Tests;

public class TranslationTests
{
    [Fact]
    public void Every_line_is_translated_in_every_language_the_mod_comes_in()
    {
        var problems = TranslationCheck.Problems(typeof(TranslationTests).Assembly, "FloorPlan", typeof(FixTexts), typeof(HomeTexts), typeof(Texts));

        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }
}
