using Microsoft.Extensions.Caching.Memory;
using SaaSPlatform.Application.Services;
using Xunit;

namespace SaaSPlatform.Tests
{
    public class TokenBlacklistServiceTests
    {
        private readonly IMemoryCache _memoryCache;
        private readonly TokenBlacklistService _blacklistService;

        public TokenBlacklistServiceTests()
        {
            _memoryCache = new MemoryCache(new MemoryCacheOptions());
            _blacklistService = new TokenBlacklistService(_memoryCache);
        }

        [Fact]
        public void IsTokenBlacklisted_TokenNotBlacklisted_ReturnsFalse()
        {
            var result = _blacklistService.IsTokenBlacklisted("some-active-token");

            Assert.False(result);
        }

        [Fact]
        public void BlacklistToken_TokenAdded_ReturnsTrue()
        {
            var token = "revoked-jwt-token-123";

            _blacklistService.BlacklistToken(token);

            Assert.True(_blacklistService.IsTokenBlacklisted(token));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void BlacklistToken_NullOrWhitespace_DoesNotThrow(string? token)
        {
            _blacklistService.BlacklistToken(token!);

            Assert.False(_blacklistService.IsTokenBlacklisted(token!));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void IsTokenBlacklisted_NullOrWhitespace_ReturnsFalse(string? token)
        {
            var result = _blacklistService.IsTokenBlacklisted(token!);

            Assert.False(result);
        }

        [Fact]
        public void BlacklistToken_TrimsWhitespace_RecognizesTrimmedToken()
        {
            var tokenWithSpaces = "  bearer-token-abc  ";

            _blacklistService.BlacklistToken(tokenWithSpaces);

            Assert.True(_blacklistService.IsTokenBlacklisted("bearer-token-abc"));
            Assert.True(_blacklistService.IsTokenBlacklisted(tokenWithSpaces));
        }
    }
}
