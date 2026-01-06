namespace SubscriptionConverter.Models;

public class ProxyNode
{
    public string Name { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty;
    public string Server { get; set; } = string.Empty;
    public int Port { get; set; }
    public string Password { get; set; } = string.Empty;
    public string Cipher { get; set; } = string.Empty;
    public bool Udp { get; set; } = true;

    // SSR 专用字段
    public string? Protocol { get; set; }
    public string? ProtocolParam { get; set; }
    public string? Obfs { get; set; }
    public string? ObfsParam { get; set; }

    // VMess 专用字段
    public string? Uuid { get; set; }
    public int? AlterId { get; set; }
    public string? Network { get; set; }
    public bool? Tls { get; set; }
    public string? Sni { get; set; }
    public WsOptions? WsOpts { get; set; }

    // Trojan 专用字段
    public bool? SkipCertVerify { get; set; }
}

public class WsOptions
{
    public string Path { get; set; } = "/";
    public Dictionary<string, string>? Headers { get; set; }
}
