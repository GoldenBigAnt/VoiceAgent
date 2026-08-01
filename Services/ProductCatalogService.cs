using System.Globalization;
using System.Text;
using System.Text.Json;
using VoiceAgent.Models;

namespace VoiceAgent.Services;

/// <summary>
/// Loads /Data/products.json once at startup and renders it as compact text that is
/// injected into the LLM system prompt. Keeping the whole catalog in the prompt is the
/// simplest way to guarantee the agent never invents a product detail.
/// </summary>
public sealed class ProductCatalogService
{
    private readonly Catalog _catalog;
    private readonly string _renderedCatalog;

    public ProductCatalogService(IWebHostEnvironment env, ILogger<ProductCatalogService> logger)
    {
        var path = Path.Combine(env.ContentRootPath, "Data", "products.json");
        if (!File.Exists(path))
            throw new FileNotFoundException($"Product catalog not found at {path}", path);

        var json = File.ReadAllText(path);
        _catalog = JsonSerializer.Deserialize<Catalog>(json)
                   ?? throw new InvalidOperationException("Product catalog could not be parsed.");

        _renderedCatalog = Render(_catalog);
        logger.LogInformation("Loaded {Count} products from {Path}.", _catalog.Products.Count, path);
    }

    public Catalog Catalog => _catalog;

    /// <summary>Plain-text catalog used inside the system prompt.</summary>
    public string AsPromptText() => _renderedCatalog;

    private static string Render(Catalog c)
    {
        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();

        sb.AppendLine($"STORE: {c.StoreName}");
        sb.AppendLine($"CURRENCY: {c.Currency}");
        sb.AppendLine($"SUPPORT HOURS: {c.SupportHours}");
        sb.AppendLine($"RETURN POLICY: {c.ReturnPolicy}");
        sb.AppendLine();
        sb.AppendLine("PRODUCT CATALOG:");

        foreach (var p in c.Products)
        {
            sb.AppendLine();
            sb.AppendLine($"- {p.Name} (id {p.Id})");
            sb.AppendLine($"  category: {p.Category}");
            sb.AppendLine($"  price: {p.Price.ToString("0.00", ci)} {c.Currency}");
            sb.AppendLine($"  availability: {(p.InStock ? "in stock" : "out of stock, restock date not yet confirmed")}");
            sb.AppendLine($"  description: {p.Description}");

            if (p.Specs.Count > 0)
            {
                var specs = string.Join("; ", p.Specs.Select(kv => $"{kv.Key}: {kv.Value}"));
                sb.AppendLine($"  specs: {specs}");
            }

            if (p.UserGuide.Count > 0)
            {
                sb.AppendLine("  user guide:");
                for (var i = 0; i < p.UserGuide.Count; i++)
                    sb.AppendLine($"    {i + 1}. {p.UserGuide[i]}");
            }

            if (p.Shipping.Count > 0)
            {
                sb.AppendLine("  shipping (region / speed / price / delivery time):");
                foreach (var (region, speeds) in p.Shipping)
                {
                    foreach (var (speed, option) in speeds)
                    {
                        var price = option.Price == 0m
                            ? "free"
                            : $"{option.Price.ToString("0.00", ci)} {c.Currency}";
                        sb.AppendLine($"    {region} / {speed} / {price} / {option.EtaDays}");
                    }
                }
            }
        }

        return sb.ToString();
    }
}
