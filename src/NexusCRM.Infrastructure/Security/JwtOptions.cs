namespace NexusCRM.Infrastructure.Security;

/// <summary>Bound from the Jwt configuration section. No secret is committed.</summary>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    /// <summary>HS256 requires at least 256 bits of key material.</summary>
    public const int MinimumSigningKeyLength = 32;

    public string Issuer { get; set; } = "NexusCRM";

    public string Audience { get; set; } = "NexusCRMClient";

    public string SigningKey { get; set; } = string.Empty;

    public int AccessTokenMinutes { get; set; } = 15;

    public int RefreshTokenDays { get; set; } = 7;
}
