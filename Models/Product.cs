using System.Text.Json.Serialization;

namespace VoiceAgent.Models;

public sealed class Catalog
{
    [JsonPropertyName("storeName")]
    public string StoreName { get; set; } = "";

    [JsonPropertyName("currency")]
    public string Currency { get; set; } = "USD";

    [JsonPropertyName("supportHours")]
    public string SupportHours { get; set; } = "";

    [JsonPropertyName("returnPolicy")]
    public string ReturnPolicy { get; set; } = "";

    [JsonPropertyName("products")]
    public List<Product> Products { get; set; } = new();
}

public sealed class Product
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("category")]
    public string Category { get; set; } = "";

    [JsonPropertyName("price")]
    public decimal Price { get; set; }

    [JsonPropertyName("inStock")]
    public bool InStock { get; set; }

    [JsonPropertyName("description")]
    public string Description { get; set; } = "";

    [JsonPropertyName("specs")]
    public Dictionary<string, string> Specs { get; set; } = new();

    [JsonPropertyName("userGuide")]
    public List<string> UserGuide { get; set; } = new();

    /// <summary>Region -> shipping speed -> price.</summary>
    [JsonPropertyName("shipping")]
    public Dictionary<string, Dictionary<string, ShippingOption>> Shipping { get; set; } = new();
}

public sealed class ShippingOption
{
    [JsonPropertyName("price")]
    public decimal Price { get; set; }

    [JsonPropertyName("etaDays")]
    public string EtaDays { get; set; } = "";
}
