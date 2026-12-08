using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using DataAccess.Games.Prompter;

namespace API.Games.Prompter.Generation;

/// <summary>Paints the idea, through Gemini's generateContent endpoint with an image response.</summary>
public sealed class GeminiIllustrator(
    HttpClient http,
    IConfiguration configuration,
    ILogger<GeminiIllustrator> logger) : IIllustrator
{
    private const string DefaultModel = "gemini-nano-banana-2.1";
    private const string DefaultBaseUrl = "https://generativelanguage.googleapis.com/v1";

    // Appended to every brief: the picture should never try to spell anything, which image models
    // reliably get wrong.
    private const string StyleNote = " No text, letters, captions or watermarks anywhere in the image.";

    public async Task<GeneratedImage> DrawAsync(string imagePrompt, CancellationToken cancellationToken)
    {
        var apiKey = configuration["Gemini:ApiKey"];
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            logger.LogError("No Gemini API key. Set Gemini:ApiKey in user-secrets or Gemini__ApiKey in the environment.");
            throw new GenerationFailedException("The illustrator is not set up on the server.");
        }

        var model = configuration["Prompter:ImageModel"] is { Length: > 0 } m ? m : DefaultModel;
        var baseUrl = configuration["Gemini:BaseUrl"] is { Length: > 0 } b ? b.TrimEnd('/') : DefaultBaseUrl;

        var body = new
        {
            contents = new[] { new { role = "user", parts = new[] { new { text = imagePrompt + StyleNote } } } },
            generationConfig = new
            {
                responseModalities = new[] { "IMAGE" },
                imageConfig = new { aspectRatio = "4:3", imageSize = "1K" },
            },
        };

        using var message = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/models/{model}:generateContent")
        {
            Content = JsonContent.Create(body),
        };
        message.Headers.Add("x-goog-api-key", apiKey);

        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(message, cancellationToken);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(e, "The illustrator call failed.");
            throw new GenerationFailedException("The illustrator did not answer. Try again.");
        }

        using (response)
        {
            var raw = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("The illustrator returned {Status}: {Body}", (int)response.StatusCode, Truncate(raw));
                throw new GenerationFailedException("The illustrator is having a moment. Try again.");
            }

            if (FindImage(raw) is { } image)
            {
                return image;
            }

            // No picture: most likely a safety block, but log what came back to be sure.
            logger.LogInformation("The illustrator returned no image: {Body}", Truncate(raw));
            throw new GenerationFailedException("The illustrator refused to paint this one. Try again.");
        }
    }

    /// <summary>The first non-thought inline image in candidates[0].content.parts, if there is one.</summary>
    private static GeneratedImage? FindImage(string raw)
    {
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(raw);
        }
        catch (JsonException)
        {
            return null;
        }

        if (root?["candidates"]?[0]?["content"]?["parts"] is not JsonArray parts)
        {
            return null;
        }

        foreach (var part in parts)
        {
            if (part?["thought"]?.GetValue<bool>() == true)
            {
                continue;
            }

            // The REST API speaks camelCase; accept the snake_case spelling too, to be safe.
            var inline = part?["inlineData"] ?? part?["inline_data"];
            var data = inline?["data"]?.GetValue<string>();
            var mime = (inline?["mimeType"] ?? inline?["mime_type"])?.GetValue<string>();

            if (!string.IsNullOrEmpty(data) && mime is not null && mime.StartsWith("image/", StringComparison.Ordinal))
            {
                return new GeneratedImage(mime, Convert.FromBase64String(data));
            }
        }

        return null;
    }

    private static string Truncate(string value) => value.Length <= 2000 ? value : value[..2000] + "…";
}
