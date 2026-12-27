using Duende.IdentityModel.Client;
using System.IdentityModel.Tokens.Jwt;
using Volo.Abp.Security.Claims;

namespace Admin.Desktop.Tools
{
    public static class TokenManager
    {
        public static string AccessToken { get; private set; } = null!;
        public static string RefreshToken { get; private set; } = null!;

        /// <summary>
        /// 当前访问令牌所属的 ABP 会话 Id（session_id 声明）。
        /// 用于个人中心「我的登录会话」标记当前设备；令牌无法解析时返回 null。
        /// </summary>
        public static string? SessionId => ReadClaim(AbpClaimTypes.SessionId);

        public static void SetTokens(TokenResponse tokenResponse)
        {
            AccessToken = tokenResponse.AccessToken!;
            RefreshToken = tokenResponse.RefreshToken!;
        }

        private static string? ReadClaim(string claimType)
        {
            if (string.IsNullOrEmpty(AccessToken))
            {
                return null;
            }

            var handler = new JwtSecurityTokenHandler();
            if (!handler.CanReadToken(AccessToken))
            {
                return null;
            }

            return handler.ReadJwtToken(AccessToken).Claims
                .FirstOrDefault(x => x.Type == claimType)?.Value;
        }
    }
}
