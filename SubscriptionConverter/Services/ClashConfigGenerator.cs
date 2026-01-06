using SubscriptionConverter.Models;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace SubscriptionConverter.Services;

public class ClashConfigGenerator
{
    public string GenerateConfig(List<ProxyNode> proxies)
    {
        return GenerateConfig(proxies, null);
    }

    public (List<ProxyNode> Proxies, List<ProxyGroupInfo> Groups)? ParseConfig(string yaml)
    {
        try
        {
            var deserializer = new DeserializerBuilder()
                .WithNamingConvention(HyphenatedNamingConvention.Instance)
                .IgnoreUnmatchedProperties()
                .Build();

            var config = deserializer.Deserialize<Dictionary<string, object>>(yaml);
            if (config == null)
                return null;

            var proxies = new List<ProxyNode>();
            var groups = new List<ProxyGroupInfo>();

            // Parse proxies
            if (config.TryGetValue("proxies", out var proxiesObj) && proxiesObj is List<object> proxiesList)
            {
                foreach (var proxyObj in proxiesList)
                {
                    if (proxyObj is Dictionary<object, object> proxyDict)
                    {
                        var proxy = ParseProxyFromDict(proxyDict);
                        if (proxy != null)
                            proxies.Add(proxy);
                    }
                }
            }

            // Parse proxy-groups
            if (config.TryGetValue("proxy-groups", out var groupsObj) && groupsObj is List<object> groupsList)
            {
                foreach (var groupObj in groupsList)
                {
                    if (groupObj is Dictionary<object, object> groupDict)
                    {
                        var group = ParseGroupFromDict(groupDict);
                        if (group != null)
                            groups.Add(group);
                    }
                }
            }

            return (proxies, groups);
        }
        catch
        {
            return null;
        }
    }

    private static ProxyNode? ParseProxyFromDict(Dictionary<object, object> dict)
    {
        try
        {
            var name = dict.GetValueOrDefault("name")?.ToString() ?? "";
            var type = dict.GetValueOrDefault("type")?.ToString() ?? "";
            var server = dict.GetValueOrDefault("server")?.ToString() ?? "";
            var port = Convert.ToInt32(dict.GetValueOrDefault("port") ?? 0);

            if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(type))
                return null;

            var proxy = new ProxyNode
            {
                Name = name,
                Type = type,
                Server = server,
                Port = port,
                Password = dict.GetValueOrDefault("password")?.ToString() ?? "",
                Cipher = dict.GetValueOrDefault("cipher")?.ToString() ?? "auto",
                Udp = dict.GetValueOrDefault("udp") is true
            };

            // SSR specific
            if (type == "ssr")
            {
                proxy.Protocol = dict.GetValueOrDefault("protocol")?.ToString();
                proxy.ProtocolParam = dict.GetValueOrDefault("protocol-param")?.ToString();
                proxy.Obfs = dict.GetValueOrDefault("obfs")?.ToString();
                proxy.ObfsParam = dict.GetValueOrDefault("obfs-param")?.ToString();
            }

            // VMess specific
            if (type == "vmess")
            {
                proxy.Uuid = dict.GetValueOrDefault("uuid")?.ToString();
                proxy.AlterId = Convert.ToInt32(dict.GetValueOrDefault("alterId") ?? dict.GetValueOrDefault("alterid") ?? 0);
                proxy.Network = dict.GetValueOrDefault("network")?.ToString();
                proxy.Tls = dict.GetValueOrDefault("tls") is true;

                if (dict.GetValueOrDefault("ws-opts") is Dictionary<object, object> wsOpts)
                {
                    proxy.WsOpts = new WsOptions
                    {
                        Path = wsOpts.GetValueOrDefault("path")?.ToString() ?? "/"
                    };
                    if (wsOpts.GetValueOrDefault("headers") is Dictionary<object, object> headers)
                    {
                        proxy.WsOpts.Headers = headers.ToDictionary(
                            kv => kv.Key.ToString()!,
                            kv => kv.Value?.ToString() ?? "");
                    }
                }
            }

            // Trojan specific
            if (type == "trojan")
            {
                proxy.Sni = dict.GetValueOrDefault("sni")?.ToString();
                proxy.SkipCertVerify = dict.GetValueOrDefault("skip-cert-verify") is true;
            }

            return proxy;
        }
        catch
        {
            return null;
        }
    }

    private static ProxyGroupInfo? ParseGroupFromDict(Dictionary<object, object> dict)
    {
        try
        {
            var name = dict.GetValueOrDefault("name")?.ToString() ?? "";
            var type = dict.GetValueOrDefault("type")?.ToString() ?? "select";

            if (string.IsNullOrEmpty(name))
                return null;

            var group = new ProxyGroupInfo
            {
                Name = name,
                Type = type,
                Nodes = new List<string>()
            };

            if (dict.GetValueOrDefault("proxies") is List<object> proxies)
            {
                foreach (var p in proxies)
                {
                    var nodeName = p?.ToString();
                    if (!string.IsNullOrEmpty(nodeName))
                        group.Nodes.Add(nodeName);
                }
            }

            return group;
        }
        catch
        {
            return null;
        }
    }

    public string GenerateConfig(List<ProxyNode> proxies, List<ProxyGroupInfo>? customGroups)
    {
        var proxyList = new List<Dictionary<string, object>>();
        var proxyNames = new List<string>();

        foreach (var proxy in proxies)
        {
            var proxyDict = ConvertProxyToDict(proxy);
            if (proxyDict != null)
            {
                proxyList.Add(proxyDict);
                proxyNames.Add(proxy.Name);
            }
        }

        var config = new Dictionary<string, object>
        {
            ["port"] = 7890,
            ["socks-port"] = 7891,
            ["allow-lan"] = false,
            ["mode"] = "Rule",
            ["log-level"] = "info",
            ["external-controller"] = "127.0.0.1:9090",
            ["unified-delay"] = true,
            ["hosts"] = new Dictionary<string, string>
            {
                ["time.facebook.com"] = "17.253.84.125",
                ["time.android.com"] = "17.253.84.125"
            },
            ["proxies"] = proxyList,
            ["proxy-groups"] = GenerateProxyGroups(proxyNames, customGroups),
            ["rules"] = GenerateRules(customGroups)
        };

        var serializer = new SerializerBuilder()
            .WithNamingConvention(HyphenatedNamingConvention.Instance)
            .ConfigureDefaultValuesHandling(DefaultValuesHandling.OmitNull)
            .Build();

        return serializer.Serialize(config);
    }

    private static List<Dictionary<string, object>> GenerateProxyGroups(List<string> proxyNames, List<ProxyGroupInfo>? customGroups)
    {
        var groups = new List<Dictionary<string, object>>();

        if (customGroups != null && customGroups.Count > 0)
        {
            foreach (var group in customGroups)
            {
                var groupDict = new Dictionary<string, object>
                {
                    ["name"] = group.Name,
                    ["type"] = group.Type,
                    ["proxies"] = group.Nodes.Count > 0 ? group.Nodes : new List<string> { "DIRECT" }
                };
                groups.Add(groupDict);
            }
        }
        else
        {
            // 默认分组 - 如果没有自定义分组，使用所有代理节点
            var selectProxies = new List<string>(proxyNames) { "DIRECT" };

            groups.Add(new Dictionary<string, object>
            {
                ["name"] = "Proxy",
                ["type"] = "select",
                ["proxies"] = selectProxies
            });
            groups.Add(new Dictionary<string, object>
            {
                ["name"] = "Final",
                ["type"] = "select",
                ["proxies"] = new List<string> { "Proxy", "DIRECT" }
            });
        }

        return groups;
    }

    private static List<string> GenerateRules(List<ProxyGroupInfo>? customGroups)
    {
        var rules = new List<string>();
        var groupNames = customGroups?.Select(g => g.Name).ToHashSet() ?? new HashSet<string>();
        var hasProxy = groupNames.Contains("Proxy") || customGroups == null || customGroups.Count == 0;
        var proxyTarget = hasProxy ? "Proxy" : (groupNames.FirstOrDefault() ?? "DIRECT");

        // Mail ports
        rules.AddRange(new[]
        {
            "DST-PORT,25,DIRECT",
            "DST-PORT,465,DIRECT",
            "DST-PORT,587,DIRECT",
            "DST-PORT,993,DIRECT",
            "DST-PORT,995,DIRECT"
        });

        // Microsoft/Office direct
        rules.AddRange(new[]
        {
            "DOMAIN-SUFFIX,office.com,DIRECT",
            "DOMAIN,ocws.officeapps.live.com,DIRECT",
            "DOMAIN-SUFFIX,events.data.microsoft.com,DIRECT",
            "DOMAIN-SUFFIX,dcg.microsoft.com,DIRECT",
            "DOMAIN-SUFFIX,dl.delivery.mp.microsoft.com,DIRECT",
            "DOMAIN-SUFFIX,download.windowsupdate.com,DIRECT",
            "DOMAIN,cn.bing.com,DIRECT"
        });

        // Epic Games direct
        rules.AddRange(new[]
        {
            "DOMAIN,epicgames-download1.akamaized.net,DIRECT",
            "DOMAIN,epicgames-download0.akamaized.net,DIRECT"
        });

        // Telegram
        rules.AddRange(new[]
        {
            $"DOMAIN-SUFFIX,t.me,{proxyTarget}",
            $"DOMAIN-SUFFIX,tdesktop.com,{proxyTarget}",
            $"DOMAIN-SUFFIX,telegra.ph,{proxyTarget}",
            $"DOMAIN-SUFFIX,telegram.me,{proxyTarget}",
            $"DOMAIN-SUFFIX,telegram.org,{proxyTarget}",
            $"DOMAIN-SUFFIX,telesco.pe,{proxyTarget}",
            $"IP-CIDR,91.108.0.0/16,{proxyTarget},no-resolve",
            $"IP-CIDR,149.154.160.0/20,{proxyTarget},no-resolve"
        });

        // OpenAI
        rules.AddRange(new[]
        {
            $"DOMAIN-KEYWORD,openai,{proxyTarget}",
            $"DOMAIN-SUFFIX,openai.com,{proxyTarget}",
            $"DOMAIN-SUFFIX,auth0.com,{proxyTarget}",
            $"DOMAIN-SUFFIX,challenges.cloudflare.com,{proxyTarget}"
        });

        // Google
        rules.AddRange(new[]
        {
            $"DOMAIN-SUFFIX,google.com,{proxyTarget}",
            $"DOMAIN-SUFFIX,google.com.hk,{proxyTarget}",
            $"DOMAIN-SUFFIX,googleapis.com,{proxyTarget}",
            $"DOMAIN-SUFFIX,googlevideo.com,{proxyTarget}",
            $"DOMAIN-SUFFIX,youtube.com,{proxyTarget}",
            $"DOMAIN-SUFFIX,ytimg.com,{proxyTarget}",
            $"DOMAIN-SUFFIX,ggpht.com,{proxyTarget}",
            $"DOMAIN-SUFFIX,gstatic.com,{proxyTarget}"
        });

        // GitHub
        rules.AddRange(new[]
        {
            $"DOMAIN-SUFFIX,github.com,{proxyTarget}",
            $"DOMAIN-SUFFIX,github.io,{proxyTarget}",
            $"DOMAIN-SUFFIX,githubusercontent.com,{proxyTarget}",
            $"DOMAIN-SUFFIX,githubassets.com,{proxyTarget}"
        });

        // Twitter
        rules.AddRange(new[]
        {
            $"DOMAIN-SUFFIX,twitter.com,{proxyTarget}",
            $"DOMAIN-SUFFIX,x.com,{proxyTarget}",
            $"DOMAIN-SUFFIX,twimg.com,{proxyTarget}",
            $"DOMAIN-SUFFIX,t.co,{proxyTarget}"
        });

        // Facebook
        rules.AddRange(new[]
        {
            $"DOMAIN-SUFFIX,facebook.com,{proxyTarget}",
            $"DOMAIN-SUFFIX,fbcdn.net,{proxyTarget}",
            $"DOMAIN-SUFFIX,fb.com,{proxyTarget}",
            $"DOMAIN-SUFFIX,instagram.com,{proxyTarget}"
        });

        // Netflix
        rules.AddRange(new[]
        {
            $"DOMAIN-SUFFIX,netflix.com,{proxyTarget}",
            $"DOMAIN-SUFFIX,netflix.net,{proxyTarget}",
            $"DOMAIN-SUFFIX,nflxext.com,{proxyTarget}",
            $"DOMAIN-SUFFIX,nflximg.com,{proxyTarget}",
            $"DOMAIN-SUFFIX,nflximg.net,{proxyTarget}",
            $"DOMAIN-SUFFIX,nflxso.net,{proxyTarget}",
            $"DOMAIN-SUFFIX,nflxvideo.net,{proxyTarget}"
        });

        // Spotify
        rules.AddRange(new[]
        {
            $"DOMAIN-SUFFIX,spotify.com,{proxyTarget}",
            $"DOMAIN-SUFFIX,scdn.co,{proxyTarget}"
        });

        // Discord
        rules.AddRange(new[]
        {
            $"DOMAIN-SUFFIX,discord.com,{proxyTarget}",
            $"DOMAIN-SUFFIX,discord.gg,{proxyTarget}",
            $"DOMAIN-SUFFIX,discordapp.com,{proxyTarget}",
            $"DOMAIN-SUFFIX,discordapp.net,{proxyTarget}"
        });

        // Wikipedia
        rules.AddRange(new[]
        {
            $"DOMAIN-SUFFIX,wikipedia.org,{proxyTarget}",
            $"DOMAIN-SUFFIX,wikimedia.org,{proxyTarget}"
        });

        // Local/Private
        rules.AddRange(new[]
        {
            "DOMAIN-SUFFIX,local,DIRECT",
            "IP-CIDR,192.168.0.0/16,DIRECT,no-resolve",
            "IP-CIDR,10.0.0.0/8,DIRECT,no-resolve",
            "IP-CIDR,172.16.0.0/12,DIRECT,no-resolve",
            "IP-CIDR,127.0.0.0/8,DIRECT,no-resolve",
            "IP-CIDR,100.64.0.0/10,DIRECT,no-resolve",
            "IP-CIDR6,::1/128,DIRECT,no-resolve",
            "IP-CIDR6,fc00::/7,DIRECT,no-resolve",
            "IP-CIDR6,fe80::/10,DIRECT,no-resolve",
            "IP-CIDR6,fd00::/8,DIRECT,no-resolve"
        });

        // Multicast reject
        rules.Add("IP-CIDR,224.0.0.0/4,REJECT,no-resolve");

        // China
        rules.Add("GEOIP,CN,DIRECT");

        // Final
        if (groupNames.Contains("Final"))
        {
            rules.Add("MATCH,Final");
        }
        else
        {
            rules.Add($"MATCH,{proxyTarget}");
        }

        return rules;
    }

    private static Dictionary<string, object>? ConvertProxyToDict(ProxyNode proxy)
    {
        var dict = new Dictionary<string, object>
        {
            ["name"] = proxy.Name,
            ["type"] = proxy.Type,
            ["server"] = proxy.Server,
            ["port"] = proxy.Port
        };

        switch (proxy.Type)
        {
            case "ss":
                dict["cipher"] = proxy.Cipher;
                dict["password"] = proxy.Password;
                dict["udp"] = proxy.Udp;
                break;

            case "ssr":
                dict["cipher"] = proxy.Cipher;
                dict["password"] = proxy.Password;
                dict["protocol"] = proxy.Protocol ?? "origin";
                dict["obfs"] = proxy.Obfs ?? "plain";
                if (!string.IsNullOrEmpty(proxy.ProtocolParam))
                    dict["protocol-param"] = proxy.ProtocolParam;
                if (!string.IsNullOrEmpty(proxy.ObfsParam))
                    dict["obfs-param"] = proxy.ObfsParam;
                dict["udp"] = proxy.Udp;
                break;

            case "vmess":
                dict["uuid"] = proxy.Uuid ?? "";
                dict["alterId"] = proxy.AlterId ?? 0;
                dict["cipher"] = proxy.Cipher;
                if (!string.IsNullOrEmpty(proxy.Network))
                    dict["network"] = proxy.Network;
                if (proxy.Tls == true)
                    dict["tls"] = true;
                if (proxy.WsOpts != null)
                {
                    var wsOpts = new Dictionary<string, object>
                    {
                        ["path"] = proxy.WsOpts.Path
                    };
                    if (proxy.WsOpts.Headers != null && proxy.WsOpts.Headers.Count > 0)
                        wsOpts["headers"] = proxy.WsOpts.Headers;
                    dict["ws-opts"] = wsOpts;
                }
                break;

            case "trojan":
                dict["password"] = proxy.Password;
                if (proxy.SkipCertVerify == true)
                    dict["skip-cert-verify"] = true;
                if (!string.IsNullOrEmpty(proxy.Sni))
                    dict["sni"] = proxy.Sni;
                break;

            default:
                return null;
        }

        return dict;
    }
}
