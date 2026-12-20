using BuildingBlocks.Core.Extensions;
using Xunit;

namespace BuildingBlocks.Unit.Tests.Core;

public sealed class StringExtensionsTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   \t\r\n")]
    public void CleanWhitespaceOrNull_returns_null_when_no_text_remains(string? value)
        => Assert.Null(value.CleanWhitespaceOrNull());

    [Fact]
    public void CleanWhitespaceOrNull_trims_and_collapses_whitespace()
        => Assert.Equal("Koło Gospodyń Wiejskich", "  Koło \t Gospodyń\r\nWiejskich  ".CleanWhitespaceOrNull());
}
