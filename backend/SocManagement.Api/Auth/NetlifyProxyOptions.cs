namespace SocManagement.Api.Auth;

public class NetlifyProxyOptions
{
    public const string SectionName = "NetlifyProxy";

    public string? SigningSecret { get; set; }

    public bool RequireSignature { get; set; }
}
