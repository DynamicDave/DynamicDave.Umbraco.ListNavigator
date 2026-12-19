using DynamicDave.Umbraco.ListNavigator.Jump;

namespace DynamicDave.Umbraco.ListNavigator.Tests;

public class NameBucketTests
{
    [Theory]
    [InlineData("éclair", 'E')]
    [InlineData("Ölmotor", 'O')]
    [InlineData("ijs", 'I')]
    public void Bucket_folds_accents_and_case(string name, char expected)
        => Assert.Equal(expected, NameBucket.Of(name));

    [Theory]
    [InlineData("Ørsted", 'O')]
    [InlineData("øl", 'O')]
    [InlineData("Æble", 'A')]
    [InlineData("ærø", 'A')]
    [InlineData("Œuvre", 'O')]
    [InlineData("ß-test", 'S')]
    [InlineData("Łódź", 'L')]
    [InlineData("Đakovo", 'D')]
    [InlineData("Ðorg", 'D')]
    [InlineData("Þórr", 'T')]
    [InlineData("Ångström", 'A')]
    public void Bucket_folds_letters_that_do_not_decompose(string name, char expected)
        => Assert.Equal(expected, NameBucket.Of(name));

    [Theory]
    [InlineData("3D-printer")]
    [InlineData("\"Quoted\"")]
    [InlineData("")]
    [InlineData(null)]
    public void Bucket_puts_digits_symbols_and_empty_in_hash(string? name)
        => Assert.Equal('#', NameBucket.Of(name));

    [Fact]
    public void Rank_orders_hash_before_letters()
    {
        Assert.Equal(0, NameBucket.Rank('#'));
        Assert.Equal(1, NameBucket.Rank('A'));
        Assert.Equal(26, NameBucket.Rank('Z'));
    }
}
