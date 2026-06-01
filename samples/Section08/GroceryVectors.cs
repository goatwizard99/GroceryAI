using Azure.AI.OpenAI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.VectorData;
using Microsoft.SemanticKernel.Connectors.SqliteVec;
using OpenAI;
using Samples.SampleUtilities;


namespace Samples.Section08
{
    public static class GroceryVectors
    {
        public static async Task RunSample()
        {
            List<ShoppingCartItem> shoppingHistory =
            [
                new(
                Store: "Heinens",
                ProductName: "Whole Milk",
                Brand: "Horizon",
                Department: "Dairy",
                Quantity: 1,
                Unit: "gallon",
                Notes: "Usually bought weekly for the family"),

            new(
                Store: "Heinens",
                ProductName: "Eggs",
                Brand: "Vital Farms",
                Department: "Dairy",
                Quantity: 1,
                Unit: "dozen",
                Notes: "Usually bought for breakfast"),

            new(
                Store: "Heinens",
                ProductName: "Bananas",
                Brand: "Heinen's",
                Department: "Produce",
                Quantity: 6,
                Unit: "each",
                Notes: "Usually bought weekly"),

            new(
                Store: "Heinens",
                ProductName: "Sourdough Bread",
                Brand: "Heinen's Bakery",
                Department: "Bakery",
                Quantity: 1,
                Unit: "loaf",
                Notes: "Good for sandwiches"),

            new(
                Store: "Heinens",
                ProductName: "Chicken Breast",
                Brand: "Heinen's",
                Department: "Meat",
                Quantity: 2,
                Unit: "pounds",
                Notes: "Used for dinners during the week")
            ];

            string apiKey = SecretManager.GetOpenAIApiKey();

            OpenAIClient client = new OpenAIClient(apiKey);

            IEmbeddingGenerator<string, Embedding<float>> embeddingGenerator =
                client
                    .GetEmbeddingClient("text-embedding-3-small")
                    .AsIEmbeddingGenerator();

            string connectionString =
                $"Data Source={Path.GetTempPath()}\\heinens-shopping-memory.db";

            VectorStore vectorStore =
                new SqliteVectorStore(
                    connectionString,
                    new SqliteVectorStoreOptions
                    {
                        EmbeddingGenerator = embeddingGenerator
                    });

            VectorStoreCollection<string, ShoppingMemoryVectorRecord> collection =
                vectorStore.GetCollection<string, ShoppingMemoryVectorRecord>(
                    "shopping_memory");

            await collection.EnsureCollectionExistsAsync();

            Console.Write("Import shopping memory data? (Y/N): ");
            ConsoleKeyInfo key = Console.ReadKey();

            if (key.Key == ConsoleKey.Y)
            {
                await collection.EnsureCollectionDeletedAsync();
                await collection.EnsureCollectionExistsAsync();

                Console.Clear();

                int counter = 0;

                foreach (ShoppingCartItem item in shoppingHistory)
                {
                    counter++;

                    Console.Write(
                        $"\rEmbedding shopping item: {counter}/{shoppingHistory.Count}");

                    await collection.UpsertAsync(new ShoppingMemoryVectorRecord
                    {
                        Id = CreateStableShoppingItemId(item),
                        Store = item.Store,
                        ProductName = item.ProductName,
                        Brand = item.Brand,
                        Department = item.Department,
                        Quantity = item.Quantity,
                        Unit = item.Unit,
                        Notes = item.Notes
                    });
                }

                Console.WriteLine();
                Console.WriteLine("Shopping memory import complete.");
            }

            Console.WriteLine();
            Console.WriteLine("Listing all shopping memory records:");
            Console.WriteLine();

            await foreach (ShoppingMemoryVectorRecord record in
                           collection.GetAsync(
                               record => record.Id != string.Empty,
                               int.MaxValue))
            {
                Console.WriteLine($"ID: {record.Id}");
                Console.WriteLine($"Store: {record.Store}");
                Console.WriteLine($"Product: {record.ProductName}");
                Console.WriteLine($"Brand: {record.Brand}");
                Console.WriteLine($"Department: {record.Department}");
                Console.WriteLine($"Quantity: {record.Quantity} {record.Unit}");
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

        public record ShoppingCartItem(
            string Store,
            string ProductName,
            string Brand,
            string Department,
            int Quantity,
            string Unit,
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
            public required int Quantity { get; set; }

            [VectorStoreData]
            public required string Unit { get; set; }

            [VectorStoreData]
            public required string Notes { get; set; }

            [VectorStoreVector(1536)]
            public string Vector =>
                $"Store: {Store}. " +
                $"Product: {ProductName}. " +
                $"Brand: {Brand}. " +
                $"Department: {Department}. " +
                $"Quantity: {Quantity} {Unit}. " +
                $"Notes: {Notes}.";
        }
    }
}
