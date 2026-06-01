using Azure.AI.OpenAI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.VectorData;
using Microsoft.Playwright;
using Microsoft.SemanticKernel.Connectors.SqliteVec;
using OpenAI;
using Samples.SampleUtilities;
using System.Text.Json;

namespace Samples.Section08;

public static class HeinensShoppingMemory
{
    public static async Task RunSample()
    {
        HeinensPlaywrightScraper scraper = new();
        IReadOnlyList<ShoppingCartItem> shoppingHistory = await scraper.ScrapeFavoritesAsync();

        await File.WriteAllTextAsync(
            HeinensPlaywrightScraper.ScrapedItemsFileName,
            JsonSerializer.Serialize(shoppingHistory, new JsonSerializerOptions
            {
                WriteIndented = true
            }));

        Console.WriteLine();
        Console.WriteLine($"Saved scraped items to {HeinensPlaywrightScraper.ScrapedItemsFileName}");

        if (shoppingHistory.Count == 0)
        {
            Console.WriteLine();
            Console.WriteLine("No Heinen's favorites were found on the page.");
            Console.WriteLine("Inspect the page markup in your browser and update these selector constants in HeinensPlaywrightScraper:");
            Console.WriteLine($"- {nameof(HeinensPlaywrightScraper.ProductCardSelector)}");
            Console.WriteLine($"- {nameof(HeinensPlaywrightScraper.ProductNameSelector)}");
            Console.WriteLine($"- {nameof(HeinensPlaywrightScraper.BrandSelector)}");
            Console.WriteLine($"- {nameof(HeinensPlaywrightScraper.DepartmentSelector)}");
            Console.WriteLine($"- {nameof(HeinensPlaywrightScraper.QuantitySelector)}");
            Console.WriteLine();
        }

        string apiKey = SecretManager.GetOpenAIApiKey();
        OpenAIClient client = new OpenAIClient(apiKey);

        IEmbeddingGenerator<string, Embedding<float>> embeddingGenerator = client
            .GetEmbeddingClient("text-embedding-3-small")
            .AsIEmbeddingGenerator();

        string connectionString = $"Data Source={Path.GetTempPath()}\\heinens-shopping-memory.db";
        VectorStore vectorStore = new SqliteVectorStore(connectionString, new SqliteVectorStoreOptions
        {
            EmbeddingGenerator = embeddingGenerator
        });

        ShoppingMemoryService shoppingMemoryService = new(vectorStore);
        await shoppingMemoryService.ImportAsync(shoppingHistory);
        await shoppingMemoryService.ListAllAsync();
    }
}

public class HeinensPlaywrightScraper
{
    public const string FavoritesUrl = "https://shop.heinens.com/sm/pickup/rsid/9/favorites";
    public const string StorageStateFileName = "heinens-login.json";
    public const string ScrapedItemsFileName = "heinens-scraped-items.json";

    // TODO: Inspect the Heinen's Favorites page and update this selector if product cards are not found.
    public const string ProductCardSelector = "[data-testid='product-card'], .product-card, article";

    // TODO: Inspect a product card and update this selector if the product name is not found.
    public const string ProductNameSelector = "[data-testid='product-name'], .product-name, h2, h3";

    // TODO: Inspect a product card and update this selector if the brand is not found.
    public const string BrandSelector = "[data-testid='brand'], .brand";

    // TODO: Inspect a product card and update this selector if the department is not found.
    public const string DepartmentSelector = "[data-testid='department'], .department";

    // TODO: Inspect a product card and update this selector if the quantity or package size is not found.
    public const string QuantitySelector = "[data-testid='quantity'], [data-testid='size'], .quantity, .size";

    public async Task<IReadOnlyList<ShoppingCartItem>> ScrapeFavoritesAsync()
    {
        using IPlaywright playwright = await Playwright.CreateAsync();

        BrowserTypeLaunchOptions launchOptions = new()
        {
            Headless = File.Exists(StorageStateFileName)
        };

        await using IBrowser browser = await playwright.Chromium.LaunchAsync(launchOptions);

        BrowserNewContextOptions contextOptions = new();
        if (File.Exists(StorageStateFileName))
        {
            contextOptions.StorageStatePath = StorageStateFileName;
        }

        await using IBrowserContext context = await browser.NewContextAsync(contextOptions);
        IPage page = await context.NewPageAsync();

        await page.GotoAsync(FavoritesUrl, new PageGotoOptions
        {
            WaitUntil = WaitUntilState.NetworkIdle,
            Timeout = 120_000
        });

        if (!File.Exists(StorageStateFileName))
        {
            Console.WriteLine("A saved Heinen's login state was not found.");
            Console.WriteLine("Log in manually in the Chromium window that just opened.");
            Console.WriteLine("After the Favorites page is loaded and you can see your products, press Enter here to save heinens-login.json.");
            Console.ReadLine();

            await context.StorageStateAsync(new BrowserContextStorageStateOptions
            {
                Path = StorageStateFileName
            });

            Console.WriteLine($"Saved login state to {StorageStateFileName}");

            await page.GotoAsync(FavoritesUrl, new PageGotoOptions
            {
                WaitUntil = WaitUntilState.NetworkIdle,
                Timeout = 120_000
            });
        }

        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        int productCount = await page.Locator(ProductCardSelector).CountAsync();
        List<ShoppingCartItem> items = [];

        for (int i = 0; i < productCount; i++)
        {
            ILocator productCard = page.Locator(ProductCardSelector).Nth(i);
            string productName = await GetInnerTextOrEmptyAsync(productCard, ProductNameSelector);

            if (string.IsNullOrWhiteSpace(productName))
            {
                continue;
            }

            string brand = await GetInnerTextOrEmptyAsync(productCard, BrandSelector);
            string department = await GetInnerTextOrEmptyAsync(productCard, DepartmentSelector);
            string quantity = await GetInnerTextOrEmptyAsync(productCard, QuantitySelector);

            items.Add(new ShoppingCartItem(
                Store: "Heinens",
                ProductName: productName,
                Brand: string.IsNullOrWhiteSpace(brand) ? "Unknown" : brand,
                Department: string.IsNullOrWhiteSpace(department) ? "Unknown" : department,
                Quantity: string.IsNullOrWhiteSpace(quantity) ? "Unknown" : quantity,
                Notes: "Scraped from Heinen's Favorites page"));
        }

        return items;
    }

    private static async Task<string> GetInnerTextOrEmptyAsync(ILocator parent, string selector)
    {
        ILocator locator = parent.Locator(selector).First;

        if (await locator.CountAsync() == 0)
        {
            return string.Empty;
        }

        try
        {
            return (await locator.InnerTextAsync(new LocatorInnerTextOptions
            {
                Timeout = 2_000
            })).Trim();
        }
        catch (Microsoft.Playwright.TimeoutException)
        {
            return string.Empty;
        }
        catch (PlaywrightException)
        {
            return string.Empty;
        }
    }
}

public class ShoppingMemoryService(VectorStore vectorStore)
{
    private readonly VectorStoreCollection<string, ShoppingMemoryVectorRecord> _collection =
        vectorStore.GetCollection<string, ShoppingMemoryVectorRecord>("shopping_memory");

    public async Task ImportAsync(IReadOnlyList<ShoppingCartItem> shoppingHistory)
    {
        await _collection.EnsureCollectionExistsAsync();

        if (shoppingHistory.Count == 0)
        {
            return;
        }

        Console.WriteLine();
        Console.WriteLine($"Upserting {shoppingHistory.Count} scraped shopping memory records into SQLiteVec...");

        int counter = 0;
        foreach (ShoppingCartItem item in shoppingHistory)
        {
            counter++;
            Console.Write($"\rEmbedding shopping item: {counter}/{shoppingHistory.Count}");

            await _collection.UpsertAsync(new ShoppingMemoryVectorRecord
            {
                Id = CreateStableShoppingItemId(item),
                Store = item.Store,
                ProductName = item.ProductName,
                Brand = item.Brand,
                Department = item.Department,
                Quantity = item.Quantity,
                Notes = item.Notes
            });
        }

        Console.WriteLine();
        Console.WriteLine("Shopping memory import complete.");
    }

    public async Task ListAllAsync()
    {
        Console.WriteLine();
        Output.Title("Listing all shopping memory records");

        await foreach (ShoppingMemoryVectorRecord record in _collection.GetAsync(record => record.Id != string.Empty, int.MaxValue))
        {
            Console.WriteLine($"ID: {record.Id}");
            Console.WriteLine($"Store: {record.Store}");
            Console.WriteLine($"Product: {record.ProductName}");
            Console.WriteLine($"Brand: {record.Brand}");
            Console.WriteLine($"Department: {record.Department}");
            Console.WriteLine($"Quantity: {record.Quantity}");
            Console.WriteLine($"Notes: {record.Notes}");
            Console.WriteLine();
        }
    }

    private static string CreateStableShoppingItemId(ShoppingCartItem item)
    {
        return $"{item.Store}|{item.ProductName}|{item.Brand}"
            .ToLowerInvariant()
            .Replace(" ", "-");
    }
}

public record ShoppingCartItem(
    string Store,
    string ProductName,
    string Brand,
    string Department,
    string Quantity,
    string Notes);

public class ShoppingMemoryVectorRecord
{
    [VectorStoreKey]
    public required string Id { get; set; }

    [VectorStoreData]
    public required string Store { get; set; }

    [VectorStoreData]
    public required string ProductName { get; set; }

    [VectorStoreData]
    public required string Brand { get; set; }

    [VectorStoreData]
    public required string Department { get; set; }

    [VectorStoreData]
    public required string Quantity { get; set; }

    [VectorStoreData]
    public required string Notes { get; set; }

    [VectorStoreVector(1536)]
    public string Vector =>
        $"Store: {Store}. " +
        $"Product: {ProductName}. " +
        $"Brand: {Brand}. " +
        $"Department: {Department}. " +
        $"Quantity: {Quantity}. " +
        $"Notes: {Notes}.";
}
