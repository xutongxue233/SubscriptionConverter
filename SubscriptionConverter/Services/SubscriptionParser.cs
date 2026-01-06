using System.Text;
using System.Text.Json;
using System.Web;
using SubscriptionConverter.Models;

namespace SubscriptionConverter.Services;

public class SubscriptionParser
{
    public List<ProxyNode> ParseUrls(string content)
    {
        var proxies = new List<ProxyNode>();
        var lines = content.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);

        foreach (var line in lines)
        {
            var trimmedLine = line.Trim();
            if (string.IsNullOrEmpty(trimmedLine))
                continue;

            ProxyNode? proxy = null;

            if (trimmedLine.StartsWith("ss://"))
                proxy = ParseSsUrl(trimmedLine);
            else if (trimmedLine.StartsWith("ssr://"))
                proxy = ParseSsrUrl(trimmedLine);
            else if (trimmedLine.StartsWith("vmess://"))
                proxy = ParseVmessUrl(trimmedLine);
            else if (trimmedLine.StartsWith("trojan://"))
                proxy = ParseTrojanUrl(trimmedLine);

            if (proxy != null)
                proxies.Add(proxy);
        }

        return EnsureUniqueNames(proxies);
    }

    private ProxyNode? ParseSsUrl(string url)
    {
        try
        {
            // ss://base64(method:password)@server:port#name
            // 或 ss://base64(method:password@server:port)#name
            var content = url[5..]; // 移除 "ss://"

            string name = "SS节点";
            if (content.Contains('#'))
            {
                var parts = content.Split('#', 2);
                content = parts[0];
                name = HttpUtility.UrlDecode(parts[1]);
            }

            string server, method, password;
            int port;

            if (content.Contains('@'))
            {
                // 新格式: base64(method:password)@server:port
                var atIndex = content.LastIndexOf('@');
                var authPart = content[..atIndex];
                var serverPart = content[(atIndex + 1)..];

                // 解析服务器部分
                var colonIndex = serverPart.LastIndexOf(':');
                server = serverPart[..colonIndex];
                port = int.Parse(serverPart[(colonIndex + 1)..]);

                // 解码认证信息
                var decodedAuth = DecodeBase64(authPart);
                var authColonIndex = decodedAuth.IndexOf(':');
                method = decodedAuth[..authColonIndex];
                password = decodedAuth[(authColonIndex + 1)..];
            }
            else
            {
                // 旧格式: 整个内容都是base64
                var decoded = DecodeBase64(content);
                var atIndex = decoded.LastIndexOf('@');
                var authPart = decoded[..atIndex];
                var serverPart = decoded[(atIndex + 1)..];

                var colonIndex = serverPart.LastIndexOf(':');
                server = serverPart[..colonIndex];
                port = int.Parse(serverPart[(colonIndex + 1)..]);

                var authColonIndex = authPart.IndexOf(':');
                method = authPart[..authColonIndex];
                password = authPart[(authColonIndex + 1)..];
            }

            return new ProxyNode
            {
                Name = name,
                Type = "ss",
                Server = server,
                Port = port,
                Cipher = method,
                Password = password,
                Udp = true
            };
        }
        catch
        {
            return null;
        }
    }

    private ProxyNode? ParseSsrUrl(string url)
    {
        try
        {
            // ssr://base64(server:port:protocol:method:obfs:password_base64/?params)
            var encoded = url[6..]; // 移除 "ssr://"
            var decoded = DecodeBase64Url(encoded);

            string mainPart, paramsPart = "";
            if (decoded.Contains("/?"))
            {
                var parts = decoded.Split("/?", 2);
                mainPart = parts[0];
                paramsPart = parts[1];
            }
            else if (decoded.Contains('?'))
            {
                var parts = decoded.Split('?', 2);
                mainPart = parts[0];
                paramsPart = parts[1];
            }
            else
            {
                mainPart = decoded;
            }

            var mainParts = mainPart.Split(':');
            if (mainParts.Length < 6)
                return null;

            var server = mainParts[0];
            var port = int.Parse(mainParts[1]);
            var protocol = mainParts[2];
            var method = mainParts[3];
            var obfs = mainParts[4];
            var passwordBase64 = mainParts[5];

            var password = DecodeBase64Url(passwordBase64);

            // 解析参数
            var paramDict = new Dictionary<string, string>();
            if (!string.IsNullOrEmpty(paramsPart))
            {
                foreach (var param in paramsPart.Split('&'))
                {
                    var kv = param.Split('=', 2);
                    if (kv.Length == 2)
                    {
                        try
                        {
                            paramDict[kv[0]] = DecodeBase64Url(kv[1]);
                        }
                        catch
                        {
                            paramDict[kv[0]] = HttpUtility.UrlDecode(kv[1]);
                        }
                    }
                }
            }

            var name = paramDict.GetValueOrDefault("remarks", "SSR节点");

            return new ProxyNode
            {
                Name = name,
                Type = "ssr",
                Server = server,
                Port = port,
                Password = password,
                Cipher = method,
                Protocol = protocol,
                ProtocolParam = paramDict.GetValueOrDefault("protoparam", ""),
                Obfs = obfs,
                ObfsParam = paramDict.GetValueOrDefault("obfsparam", ""),
                Udp = true
            };
        }
        catch
        {
            return null;
        }
    }

    private ProxyNode? ParseVmessUrl(string url)
    {
        try
        {
            var encoded = url[8..]; // 移除 "vmess://"
            var decoded = DecodeBase64(encoded);
            var config = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(decoded);

            if (config == null)
                return null;

            var proxy = new ProxyNode
            {
                Name = GetJsonString(config, "ps", "VMess节点"),
                Type = "vmess",
                Server = GetJsonString(config, "add", ""),
                Port = GetJsonInt(config, "port", 443),
                Uuid = GetJsonString(config, "id", ""),
                AlterId = GetJsonInt(config, "aid", 0),
                Cipher = GetJsonString(config, "scy", "auto"),
                Network = GetJsonString(config, "net", "tcp"),
                Tls = GetJsonString(config, "tls", "") == "tls"
            };

            if (proxy.Network == "ws")
            {
                proxy.WsOpts = new WsOptions
                {
                    Path = GetJsonString(config, "path", "/"),
                    Headers = new Dictionary<string, string>
                    {
                        ["Host"] = GetJsonString(config, "host", "")
                    }
                };
            }

            return proxy;
        }
        catch
        {
            return null;
        }
    }

    private ProxyNode? ParseTrojanUrl(string url)
    {
        try
        {
            // trojan://password@server:port?params#name
            var uri = new Uri(url);
            var password = uri.UserInfo;
            var server = uri.Host;
            var port = uri.Port;

            var name = "Trojan节点";
            if (!string.IsNullOrEmpty(uri.Fragment))
                name = HttpUtility.UrlDecode(uri.Fragment.TrimStart('#'));

            var query = HttpUtility.ParseQueryString(uri.Query);

            return new ProxyNode
            {
                Name = name,
                Type = "trojan",
                Server = server,
                Port = port,
                Password = password,
                SkipCertVerify = query["allowInsecure"] == "1",
                Sni = query["sni"] ?? server
            };
        }
        catch
        {
            return null;
        }
    }

    private static string DecodeBase64(string input)
    {
        // 补全padding
        var padding = input.Length % 4;
        if (padding > 0)
            input += new string('=', 4 - padding);

        var bytes = Convert.FromBase64String(input);
        return Encoding.UTF8.GetString(bytes);
    }

    private static string DecodeBase64Url(string input)
    {
        // URL安全的base64解码
        input = input.Replace('-', '+').Replace('_', '/');
        return DecodeBase64(input);
    }

    private static string GetJsonString(Dictionary<string, JsonElement> dict, string key, string defaultValue)
    {
        if (dict.TryGetValue(key, out var element))
        {
            return element.ValueKind switch
            {
                JsonValueKind.String => element.GetString() ?? defaultValue,
                JsonValueKind.Number => element.ToString(),
                _ => defaultValue
            };
        }
        return defaultValue;
    }

    private static int GetJsonInt(Dictionary<string, JsonElement> dict, string key, int defaultValue)
    {
        if (dict.TryGetValue(key, out var element))
        {
            return element.ValueKind switch
            {
                JsonValueKind.Number => element.GetInt32(),
                JsonValueKind.String => int.TryParse(element.GetString(), out var val) ? val : defaultValue,
                _ => defaultValue
            };
        }
        return defaultValue;
    }

    private static List<ProxyNode> EnsureUniqueNames(List<ProxyNode> proxies)
    {
        var nameCount = new Dictionary<string, int>();
        foreach (var proxy in proxies)
        {
            var originalName = proxy.Name;
            if (nameCount.TryGetValue(originalName, out var count))
            {
                nameCount[originalName] = count + 1;
                proxy.Name = $"{originalName} {count + 1}";
            }
            else
            {
                nameCount[originalName] = 0;
            }
        }
        return proxies;
    }
}
