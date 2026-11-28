using HealthTestRecommendation.Web.Services;

namespace HealthTestRecommendation.Tests.Services;

public class MlInputMapperTests
{
    [Theory]
    [InlineData("Male", "male")]
    [InlineData("female", "female")]
    [InlineData(" FEMALE ", "female")]
    [InlineData("M", "male")]
    [InlineData("f", "female")]
    public void MapGender_accepts_male_and_female(string input, string expected)
    {
        Assert.Equal(expected, MlInputMapper.MapGender(input));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("other")]
    public void MapGender_rejects_unknown_values(string? input)
    {
        Assert.Throws<ArgumentException>(() => MlInputMapper.MapGender(input));
    }

    [Theory]
    [InlineData("Rarely", 0, false)]
    [InlineData("sometimes", 1, false)]
    [InlineData("OFTEN", 2, false)]
    [InlineData(null, 1, true)]
    [InlineData("", 1, true)]
    [InlineData("weekly", 1, true)]
    public void MapFrequency_maps_labels_and_defaults(string? input, int expected, bool usedDefault)
    {
        var value = MlInputMapper.MapFrequency(input, out var actualDefault);
        Assert.Equal(expected, value);
        Assert.Equal(usedDefault, actualDefault);
    }

    [Fact]
    public void MapConditions_matches_diabetes_hypertension_and_asthma_keywords()
    {
        var mapped = MlInputMapper.MapConditions(new[]
        {
            "Type 2 diabetes",
            "high BP",
            "childhood asthma",
            "migraine"
        });

        Assert.Equal(new[] { "diabetes", "hypertension", "asthma" }, mapped);
    }

    [Fact]
    public void MapConditions_matches_sugar_and_blood_pressure()
    {
        var mapped = MlInputMapper.MapConditions(new[] { "blood sugar", "blood pressure" });
        Assert.Equal(new[] { "diabetes", "hypertension" }, mapped);
    }

    [Fact]
    public void MapConditions_ignores_unrelated_text()
    {
        var mapped = MlInputMapper.MapConditions(new[] { "seasonal allergies", "back pain" });
        Assert.Empty(mapped);
    }

    [Fact]
    public void MapDuration_and_intensity_use_defaults_when_missing()
    {
        Assert.Equal(4, MlInputMapper.MapDurationDays(4, out var durationDefault));
        Assert.False(durationDefault);
        Assert.Equal(1, MlInputMapper.MapDurationDays(null, out durationDefault));
        Assert.True(durationDefault);

        Assert.Equal(8, MlInputMapper.MapIntensity(8, out var intensityDefault));
        Assert.False(intensityDefault);
        Assert.Equal(5, MlInputMapper.MapIntensity(null, out intensityDefault));
        Assert.True(intensityDefault);
    }
}
