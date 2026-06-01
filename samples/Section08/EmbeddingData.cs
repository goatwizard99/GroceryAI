// ReSharper disable ClassNeverInstantiated.Local

using Azure.AI.OpenAI;
using Microsoft.Extensions.AI;
using OpenAI;
using Samples.SampleUtilities;
using System.ClientModel;

namespace Samples.Section08;

public static class EmbeddingData
{
    public static async Task RunSample()
    {
        //Create Raw Connection
        string apiKey = SecretManager.GetOpenAIApiKey();
        OpenAIClient client = new OpenAIClient(apiKey); //Note: This only work with OpenAI and not Azure OpenAI yet

        IEmbeddingGenerator<string, Embedding<float>> embeddingGenerator = client
            .GetEmbeddingClient("text-embedding-3-small")
            .AsIEmbeddingGenerator();

        //Small Vector
        string wifiData = "Q: What is the WI-FI Password at the Office?. A: The Password is 'Guest42'";

        Embedding<float> vectorOfWifiData = await embeddingGenerator.GenerateAsync(wifiData);

        Console.WriteLine($"Vector have: {vectorOfWifiData.Dimensions} Dimensions");
        foreach (float floatValue in vectorOfWifiData.Vector.ToArray())
        {
            Console.WriteLine(floatValue);
        }

        Output.Separator();

        //Bigger Vector
        string bookData = """
                          He was in the changeless, legend-haunted city of Arkham, with its clustering gambrel roofs that sway and sag over attics where witches hid from the King’s men in the dark,
                          olden days of the Province.
                          Nor was any spot in that city more steeped in macabre memory than the gable room which harboured him—for it was this house
                          and this room which had likewise harboured old Keziah Mason, whose flight from Salem Gaol at the last no one was ever able to explain.
                          That was in 1692—the gaoler had gone mad and babbled of a small, white-fanged furry thing which scuttled out of Keziah’s cell,
                          and not even Cotton Mather could explain the curves and angles smeared on the grey stone walls with some red, sticky fluid.
                          Possibly Gilman ought not to have studied so hard. Non-Euclidean calculus and quantum physics are enough to stretch any brain; 
                          and when one mixes them with folklore, and tries to trace a strange background of multi-dimensional reality behind the ghoulish hints of the Gothic tales and the wild whispers of the chimney-corner,
                          one can hardly expect to be wholly free from mental tension. Gilman came from Haverhill, but it was only after he had entered college in Arkham that he began to connect his mathematics with the fantastic legends of elder magic.
                          Something in the air of the hoary town worked obscurely on his imagination. The professors at Miskatonic had urged him to slacken up,
                          and had voluntarily cut down his course at several points. Moreover,
                          they had stopped him from consulting the dubious old books on forbidden secrets that were kept under lock and key in a vault at the university library.
                          But all these precautions came late in the day,
                          so that Gilman had some terrible hints from the dreaded Necronomicon of Abdul Alhazred,
                          the fragmentary Book of Eibon, and the suppressed Unaussprechlichen Kulten of von Junzt to correlate with his abstract formulae on the properties of space and the linkage of dimensions known and unknown.
                          """;

        Embedding<float> vectorOfBook = await embeddingGenerator.GenerateAsync(bookData);

        Console.WriteLine($"Vector have: {vectorOfBook.Dimensions} Dimensions");
        foreach (float floatValue in vectorOfBook.Vector.ToArray())
        {
            Console.WriteLine(floatValue);
        }
        /*Rough estimate how big a vector maximum can be
        ~6,000 words(because ~100 tokens ≈ 75 words)
        ~30,000–32,000 characters(rule of thumb: ~4 chars per token)
        ~10–12 pages of text(depending on density)
        */

        //Let's test vector similarity (normally the job of a Vector-store, but we can do it in code as a sample)
        float howCloseWifiDataAndBookDataAreToEachOther = VectorMatch.MatchScore(vectorOfWifiData.Vector, vectorOfBook.Vector);

        Embedding<float> vectorOfQuestion1 = await embeddingGenerator.GenerateAsync("How can my customer use the Wi-fi");
        float question1MatchScore = VectorMatch.MatchScore(vectorOfWifiData.Vector, vectorOfQuestion1.Vector);

        Embedding<float> vectorOfQuestion2 = await embeddingGenerator.GenerateAsync("What is the office Wifi?");
        float question2MatchScore = VectorMatch.MatchScore(vectorOfWifiData.Vector, vectorOfQuestion2.Vector);
    }
}

public static class VectorMatch
{
    public static float MatchScore(ReadOnlyMemory<float> a, ReadOnlyMemory<float> b)
    {
        float cos = CosineSimilarity(a, b);
        return cos <= 0.0f ? 0.0f : cos;
    }

    private static float CosineSimilarity(ReadOnlyMemory<float> a, ReadOnlyMemory<float> b)
    {
        ReadOnlySpan<float> sa = a.Span;
        ReadOnlySpan<float> sb = b.Span;

        if (sa.Length != sb.Length)
        {
            throw new ArgumentException("Vectors must have the same dimension.");
        }

        double dot = 0.0;
        double normA = 0.0;
        double normB = 0.0;

        for (int i = 0; i < sa.Length; i++)
        {
            double ai = sa[i];
            double bi = sb[i];

            dot += ai * bi;
            normA += ai * ai;
            normB += bi * bi;
        }

        double denom = Math.Sqrt(normA) * Math.Sqrt(normB);
        if (denom == 0.0)
        {
            return 0.0f;
        }

        return (float)(dot / denom);
    }
}