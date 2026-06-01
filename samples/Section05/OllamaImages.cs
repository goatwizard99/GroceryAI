using ModelContextProtocol.Client;

using OllamaSharp;
using System.Text;

namespace Samples.Section05;

public static class OllamaMCPX
{
    public static async Task RunSample()
    {
        Console.OutputEncoding = Encoding.UTF8;

        await using McpClient mcpClient =
            await McpClient.CreateAsync(
                new StdioClientTransport(
                    new StdioClientTransportOptions
                    {
                        Name = "filesystem",
                        Command = "npx",
                        Arguments =
                        [
                            "-y",
                            "@modelcontextprotocol/server-filesystem",

                            // folders MCP is allowed to read
                            @"C:\wizardry",
                           // @"C:\Users\wizar\Documents"
                        ]
                    }));

        IList<McpClientTool> mcpTools = await mcpClient.ListToolsAsync();

        Console.WriteLine("MCP tools:");
        foreach (McpClientTool tool in mcpTools)
        {
            Console.WriteLine($"- {tool.Name}");
        }

        var ollama = new OllamaApiClient(new Uri("http://localhost:11434"));
        ollama.SelectedModel = "dolphin-mistral:7b"; // change to your local model

        while (true)
        {
            Console.Write("> ");

            string input = Console.ReadLine() ?? "";

            if (input.Equals("exit", StringComparison.OrdinalIgnoreCase))
                break;

            // Get files in C:\wizardry
            var listResult = await mcpClient.CallToolAsync(
                "list_directory",
                new Dictionary<string, object?>
                {
                    ["path"] = @"C:\wizardry"
                });

            string fileList = string.Join(
                "\n",
                listResult.Content.Select(c => c.ToString()));

            Console.WriteLine("Reading files...");

            StringBuilder allText = new StringBuilder();

            // VERY SIMPLE parsing
            string[] lines = fileList.Split('\n');

            foreach (string line in lines)
            {
                string trimmed = line.Trim();

                // skip folders
                if (string.IsNullOrWhiteSpace(trimmed))
                    continue;

                string fullPath = Path.Combine(@"C:\wizardry", trimmed);

                try
                {
                    var readResult = await mcpClient.CallToolAsync(
                        "read_file",
                        new Dictionary<string, object?>
                        {
                            ["path"] = fullPath
                        });

                    string fileText = string.Join(
                        "\n",
                        readResult.Content.Select(c => c.ToString()));

                    allText.AppendLine($"FILE: {fullPath}");
                    allText.AppendLine(fileText);
                    allText.AppendLine();
                }
                catch
                {
                    // ignore unreadable files
                }
            }

            string prompt =
                $"""
        You are a local AI assistant.

        The following text came from files in C:\wizardry.

        {allText}

        User question:
        {input}

        Answer ONLY using the file contents if possible.
        """;

            await foreach (var chunk in ollama.GenerateAsync(prompt))
            {
                Console.Write(chunk.Response);
            }

            Console.WriteLine();
            Console.WriteLine("--------------------------------");
        }
    }
}