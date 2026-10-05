using Microsoft.Extensions.Caching.Memory;
using SaaSPlatform.Application.Interfaces;
using System;

namespace SaaSPlatform.Application.Services
{
    public class TokenBlacklistService : ITokenBlacklistService
    {
        private readonly IMemoryCache _cache;
        private static readonly TimeSpan DefaultExpiry = TimeSpan.FromMinutes(60);

        public TokenBlacklistService(IMemoryCache cache)
        {
            _cache = cache;
        }

        public void BlacklistToken(string token, TimeSpan? expiry = null)
        {
            if (string.IsNullOrWhiteSpace(token)) return;

            var key = $"bl_{token.Trim()}";
            var tokenExpiry = expiry.HasValue && expiry.Value > TimeSpan.Zero
                ? expiry.Value
                : DefaultExpiry;

            _cache.Set(key, true, tokenExpiry);
        }

        public bool IsTokenBlacklisted(string token)
        {
            if (string.IsNullOrWhiteSpace(token)) return false;

            var key = $"bl_{token.Trim()}";
            return _cache.TryGetValue(key, out _);
        }
    }
}
