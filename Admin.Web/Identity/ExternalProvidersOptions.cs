namespace Admin.Web.Identity;

/// <summary>
/// 第三方登录提供程序配置（appsettings: ExternalProviders）。
/// 只有 Enabled=true 且 ClientId/ClientSecret 均非空时才注册对应认证方案并显示登录按钮。
/// </summary>
public class ExternalProvidersOptions
{
    public List<ExternalProviderSettings> Providers { get; set; } = new();

    public IEnumerable<ExternalProviderSettings> GetEnabledProviders()
    {
        return Providers.Where(x =>
            x.Enabled &&
            !string.IsNullOrWhiteSpace(x.Name) &&
            !string.IsNullOrWhiteSpace(x.ClientId) &&
            !string.IsNullOrWhiteSpace(x.ClientSecret) &&
            IsSupported(x.Name));
    }

    public static bool IsSupported(string? name)
    {
        return name?.Trim().ToLowerInvariant() is "google" or "microsoft" or "facebook";
    }

    public static string NormalizeName(string? name)
    {
        var key = name?.Trim().ToLowerInvariant();
        return key switch
        {
            "google" => "Google",
            "microsoft" => "Microsoft",
            "facebook" => "Facebook",
            _ => name?.Trim() ?? string.Empty
        };
    }
}

public class ExternalProviderSettings
{
    public string Name { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public bool Enabled { get; set; }

    public string ClientId { get; set; } = string.Empty;

    public string ClientSecret { get; set; } = string.Empty;
}
