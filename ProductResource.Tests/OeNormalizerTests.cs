using ProductResource.Server.Services;

namespace ProductResource.Tests;

public sealed class OeNormalizerTests
{
    [Theory]
    [InlineData(" ABC-123 ", "ABC-123", "ABC123")]
    [InlineData("abc 123", "ABC123", "ABC123")]
    [InlineData("ＡＢＣ—１２３", "ABC-123", "ABC123")]
    public void Normalize_UnifiesVariants(string input, string expectedStandard, string expectedKey)
    {
        var result = OeNormalizer.Normalize(input);
        Assert.Equal(expectedStandard, result.Standard);
        Assert.Equal(expectedKey, result.Key);
    }

    [Fact]
    public void PasswordHash_VerifiesOnlyOriginalPassword()
    {
        var hash = PasswordHasher.Hash("Strong-password-123");
        Assert.True(PasswordHasher.Verify("Strong-password-123", hash));
        Assert.False(PasswordHasher.Verify("other-password", hash));
    }
}
