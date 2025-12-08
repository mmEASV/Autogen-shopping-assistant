using System.Text.Json;
using AutoGen.Core;
using System.Net.Http;
using System.Text.RegularExpressions;

namespace Autogen_research_paper_tool_calling_evaluation.Tools;

public partial class WebScrapingTools
{
    private readonly HttpClient _httpClient;

    public WebScrapingTools()
    {
        _httpClient = new HttpClient();
        _httpClient.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36");
    }

    /// <summary>
    /// Fetches a webpage and cleans the HTML to remove unnecessary code
    /// </summary>
    [Function]
    public async Task<string> FetchAndCleanWebpage(string url)
    {
        try
        {
            Console.WriteLine($"[Web Scraper] Fetching and cleaning: {url}");

            var response = await _httpClient.GetAsync(url);
            response.EnsureSuccessStatusCode();

            var htmlContent = await response.Content.ReadAsStringAsync();
            var cleanedContent = CleanHtml(htmlContent);

            Console.WriteLine($"[Web Scraper] Original size: {htmlContent.Length} bytes, Cleaned size: {cleanedContent.Length} bytes");

            return JsonSerializer.Serialize(new
            {
                status = "success",
                url = url,
                originalSize = htmlContent.Length,
                cleanedSize = cleanedContent.Length,
                reductionPercent = Math.Round((1 - (decimal)cleanedContent.Length / htmlContent.Length) * 100, 2),
                cleanedContent = cleanedContent
            });
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Web Scraper] Error: {ex.Message}");
            return JsonSerializer.Serialize(new
            {
                status = "error",
                url = url,
                error = ex.Message
            });
        }
    }

    /// <summary>
    /// Cleans HTML by extracting only text content and alt text from images
    /// Removes all HTML tags and keeps just the meaningful content
    /// </summary>
    private string CleanHtml(string html)
    {
        // Step 1: Extract alt text from images before removing tags
        var altTexts = new List<string>();
        var imgAltMatches = Regex.Matches(html, @"<img[^>]*?alt\s*=\s*[""']([^""']*)[""'][^>]*>", RegexOptions.IgnoreCase);
        foreach (Match match in imgAltMatches)
        {
            if (match.Groups.Count > 1 && !string.IsNullOrWhiteSpace(match.Groups[1].Value))
            {
                altTexts.Add(match.Groups[1].Value);
            }
        }

        // Step 2: Remove script and style tags with their content
        html = Regex.Replace(html, @"<script[^>]*>.*?</script>", " ", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        html = Regex.Replace(html, @"<style[^>]*>.*?</style>", " ", RegexOptions.IgnoreCase | RegexOptions.Singleline);

        // Step 3: Remove HTML comments
        html = Regex.Replace(html, @"<!--.*?-->", " ", RegexOptions.Singleline);

        // Step 4: Remove noscript tags with their content
        html = Regex.Replace(html, @"<noscript[^>]*>.*?</noscript>", " ", RegexOptions.IgnoreCase | RegexOptions.Singleline);

        // Step 5: Add spaces before closing tags to separate words
        html = Regex.Replace(html, @"</([ph]|div|li|td|tr|section|article|header|footer|nav|h[1-6])>", " </$1>", RegexOptions.IgnoreCase);

        // Step 6: Remove all HTML tags
        html = Regex.Replace(html, @"<[^>]*>", " ");

        // Step 7: Decode HTML entities
        html = System.Net.WebUtility.HtmlDecode(html);

        // Step 8: Add extracted alt text at the end for context
        if (altTexts.Count > 0)
        {
            html += "\n\n[Image Descriptions]: " + string.Join(", ", altTexts);
        }

        // Step 9: Collapse multiple whitespace into single spaces
        html = Regex.Replace(html, @"\s+", " ");

        // Step 10: Clean up extra spaces around newlines
        html = Regex.Replace(html, @"\s*\n\s*", "\n");

        return html.Trim();
    }

}
