using ModelContextProtocol.Client;
using OllamaSharp;
using System.Text;
using System.Text.Json;

namespace Samples.Section05;

public static class OllamaMCP
{
    public static async Task RunSample()
    {
        Console.OutputEncoding = Encoding.UTF8;

        Directory.CreateDirectory(@"C:\Portal");

        await using McpClient mcpClient =
            await McpClient.CreateAsync(
                new StdioClientTransport(
                    new StdioClientTransportOptions
                    {
                        Name = "playwright",
                        Command = "npx",
                        Arguments =
                        [
                            "-y",
                            "@playwright/mcp@latest",
                            "--browser",
                            "chromium"
                        ]
                    }));

        IList<McpClientTool> mcpTools =
            await mcpClient.ListToolsAsync();

        Console.WriteLine("MCP tools:");

        foreach (McpClientTool tool in mcpTools)
        {
            Console.WriteLine($"- {tool.Name}");
        }

        var ollama =
            new OllamaApiClient(
                new Uri("http://localhost:11434"));

        ollama.SelectedModel = "dolphin-mistral:7b";

        HttpClient http = new HttpClient();

        while (true)
        {
            Console.WriteLine();
            Console.Write("Website URL> ");

            string url = Console.ReadLine() ?? "";

            if (url.Equals("exit", StringComparison.OrdinalIgnoreCase))
                break;

            if (!url.StartsWith("http"))
            {
                Console.WriteLine("Enter full URL");
                continue;
            }

            try
            {
                Console.WriteLine("Opening website...");

                await mcpClient.CallToolAsync(
                    "browser_navigate",
                    new Dictionary<string, object?>
                    {
                        ["url"] = url
                    });

                Console.WriteLine("Extracting images...");

                var imageResult =
                    await mcpClient.CallToolAsync(
                        "browser_evaluate",
                        new Dictionary<string, object?>
                        {
                            ["function"] =
                            """
                            () => JSON.stringify(
                                Array.from(document.images)
                                    .map(img => img.currentSrc || img.src)
                                    .filter(src => src && src.startsWith('http'))
                            )
                            """
                        });

                string raw =
                    string.Join(
                        "",
                        imageResult.Content.Select(c => c.ToString()));

                Console.WriteLine();
                Console.WriteLine("RAW IMAGE RESULT:");
                Console.WriteLine(raw);
                Console.WriteLine();

                int start = raw.IndexOf('[');
                int end = raw.LastIndexOf(']');

                if (start < 0 || end < 0)
                {
                    Console.WriteLine("Failed to find JSON array in result.");
                    continue;
                }

                string json = raw.Substring(start, end - start + 1);

                // MCP may return escaped JSON like [\"url\"]
                json = json.Replace("\\\"", "\"");

                List<string> imageUrls =
                    JsonSerializer.Deserialize<List<string>>(json)
                    ?? new List<string>();

                if (imageUrls.Count == 0)
                {
                    Console.WriteLine("No images found.");
                    continue;
                }

                Console.WriteLine($"Found {imageUrls.Count} images");

                string prompt =
                    $"""
                    I scraped image URLs from this website:

                    {url}

                    Image URLs:
                    {string.Join("\n", imageUrls.Take(50))}

                    First summarize what types of images these probably are.
                    Then ask whether the user wants to download them.
                    """;

                Console.WriteLine();
                Console.WriteLine("Ollama Summary:");
                Console.WriteLine();

                await foreach (var chunk in ollama.GenerateAsync(prompt))
                {
                    Console.Write(chunk.Response);
                }

                Console.WriteLine();
                Console.WriteLine();

                Console.Write("Download these images to C:\\Portal? yes/no > ");

                string answer = Console.ReadLine() ?? "";

                if (!answer.Equals("yes", StringComparison.OrdinalIgnoreCase) &&
                    !answer.Equals("y", StringComparison.OrdinalIgnoreCase))
                {
                    Console.WriteLine("Download cancelled.");
                    Console.WriteLine("--------------------------------");
                    continue;
                }

                int index = 0;

                foreach (string imageUrl in imageUrls.Distinct())
                {
                    try
                    {
                        Uri uri = new Uri(imageUrl);

                        string extension =
                            Path.GetExtension(uri.AbsolutePath);

                        if (string.IsNullOrWhiteSpace(extension))
                            extension = ".jpg";

                        if (extension.Length > 5)
                            extension = ".jpg";

                        string fileName =
                            $"image_{index}{extension}";

                        string fullPath =
                            Path.Combine(
                                @"C:\Portal",
                                fileName);

                        byte[] bytes =
                            await http.GetByteArrayAsync(imageUrl);

                        await File.WriteAllBytesAsync(fullPath, bytes);

                        Console.WriteLine($"Saved: {fullPath}");

                        index++;
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"Failed: {imageUrl}");
                        Console.WriteLine(ex.Message);
                    }
                }

                Console.WriteLine();
                Console.WriteLine($"Downloaded {index} images to C:\\Portal");
                Console.WriteLine("--------------------------------");
            }
            catch (Exception ex)
            {
                Console.WriteLine();
                Console.WriteLine("ERROR:");
                Console.WriteLine(ex.Message);
                Console.WriteLine(ex.StackTrace);
            }
        }
    }
}