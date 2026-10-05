using System;

namespace SaaSPlatform.Application.Interfaces
{
    public interface ITokenBlacklistService
    {
        void BlacklistToken(string token, TimeSpan? expiry = null);
        bool IsTokenBlacklisted(string token);
    }
}
