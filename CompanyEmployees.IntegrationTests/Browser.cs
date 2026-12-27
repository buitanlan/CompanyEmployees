using System.Net;
using System.Text.RegularExpressions;

namespace CompanyEmployees.IntegrationTests;

public sealed record Page(HttpStatusCode Status, Uri Url, string Body);

/// <summary>A minimal browser: keeps cookies, follows redirects and submits HTML forms.</summary>
public sealed class Browser : IDisposable
{
    private readonly HttpClient _http = new(CreateHandler());

    public static HttpClientHandler CreateHandler() => new()
    {
        AllowAutoRedirect = false,
        CookieContainer = new CookieContainer(),
        // Test traffic to localhost only.
        ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator
    };

    public void Dispose() => _http.Dispose();

    /// <param name="url">Address to open.</param>
    /// <param name="form">When given, the request is a form POST.</param>
    /// <param name="stopAt">Return without requesting a redirect target that starts with this.</param>
    public async Task<Page> OpenAsync(string url, IDictionary<string, string>? form = null, string? stopAt = null)
    {
        var uri = new Uri(url);
        for (var hop = 0; hop < 15; hop++)
        {
            using var response = form is null
                ? await _http.GetAsync(uri)
                : await _http.PostAsync(uri, new FormUrlEncodedContent(form));

            if (response.Headers.Location is not { } location)
                return new Page(response.StatusCode, uri, await response.Content.ReadAsStringAsync());

            uri = new Uri(uri, location);
            form = null;
            if (stopAt is not null && uri.AbsoluteUri.StartsWith(stopAt))
                return new Page(response.StatusCode, uri, string.Empty);
        }

        throw new InvalidOperationException("Too many redirects.");
    }

    /// <summary>Submits the first form of the page with its inputs plus the given values.</summary>
    public Task<Page> SubmitAsync(Page page, Dictionary<string, string>? values = null, string? stopAt = null)
    {
        var form = Regex.Match(page.Body, "<form([^>]*)>(.*?)</form>", RegexOptions.Singleline);
        Assert.True(form.Success, $"No form on {page.Url} ({page.Status}).");

        var fields = new Dictionary<string, string>();
        foreach (Match input in Regex.Matches(form.Groups[2].Value, "<input[^>]*>"))
        {
            var name = Attribute(input.Value, "name");
            // Unchecked checkboxes are not sent by browsers.
            if (name is not null && Attribute(input.Value, "type") != "checkbox")
                fields[name] = Attribute(input.Value, "value") ?? string.Empty;
        }

        foreach (var (name, value) in values ?? [])
            fields[name] = value;

        var action = Attribute(form.Groups[1].Value, "action");
        var target = string.IsNullOrEmpty(action) ? page.Url : new Uri(page.Url, action);
        return OpenAsync(target.AbsoluteUri, fields, stopAt);
    }

    private static string? Attribute(string tag, string name)
    {
        var match = Regex.Match(tag, $"\\b{name}=[\"']([^\"']*)[\"']");
        return match.Success ? WebUtility.HtmlDecode(match.Groups[1].Value) : null;
    }
}
