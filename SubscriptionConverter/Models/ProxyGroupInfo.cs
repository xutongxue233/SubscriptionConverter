namespace SubscriptionConverter.Models;

public class ProxyGroupInfo
{
    public string Name { get; set; } = string.Empty;
    public string Type { get; set; } = "select";
    public List<string> Nodes { get; set; } = new();
}
