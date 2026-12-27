using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Web;

namespace CompanyEmployees.IntegrationTests;

[Collection("apps")]
public class OpenIddictFlowTests(AppFixture app)
{
    internal const string Admin = "john@mail.com";
    internal const string AdminPassword = "JohnPassword";
    internal const string Visitor = "jane@mail.com";
    internal const string VisitorPassword = "JanePassword";
    internal const string ClientId = "companyemployeeclient";
    internal const string ClientSecret = "CompanyEmployeeClientSecret";
    internal const string Callback = AppFixture.Client + "/signin-oidc";
    internal const string CompanyUrl = AppFixture.Api + "/api/companies/c9d4c053-49b6-410c-bc78-2d54a9991870";

    // ---------- MVC client ----------

    [Fact]
    public async Task Administrator_can_sign_in_and_open_protected_pages()
    {
        using var browser = new Browser();
        await SignInToClientAsync(browser, Admin, AdminPassword);

        await AssertOpensAsync(browser, "/Home/Companies");
        await AssertOpensAsync(browser, "/Home/Privacy");
    }

    [Fact]
    public async Task Visitor_is_denied_administrator_pages()
    {
        using var browser = new Browser();
        await SignInToClientAsync(browser, Visitor, VisitorPassword);

        foreach (var path in new[] { "/Home/Companies", "/Home/Privacy" })
        {
            var page = await browser.OpenAsync(AppFixture.Client + path);
            Assert.Equal("/Auth/AccessDenied", page.Url.AbsolutePath);
        }
    }

    [Fact]
    public async Task Logout_returns_to_client_and_ends_session()
    {
        using var browser = new Browser();
        await SignInToClientAsync(browser, Admin, AdminPassword);

        var confirmation = await browser.OpenAsync(AppFixture.Client + "/Auth/Logout");
        Assert.Equal("/connect/logout", confirmation.Url.AbsolutePath);
        var home = await browser.SubmitAsync(confirmation);
        Assert.StartsWith(AppFixture.Client, home.Url.AbsoluteUri);

        var page = await browser.OpenAsync(AppFixture.Client + "/Home/Companies");
        Assert.Equal("/Account/Login", page.Url.AbsolutePath);
    }

    [Fact]
    [Trait("Category", "Slow")]
    public async Task Client_renews_expired_access_token_and_recovers_from_failed_refresh()
    {
        using var browser = new Browser();
        await SignInToClientAsync(browser, Admin, AdminPassword);

        // Access tokens live 120 seconds.
        await Task.Delay(TimeSpan.FromSeconds(125));
        await AssertOpensAsync(browser, "/Home/Privacy");
        await AssertOpensAsync(browser, "/Home/Companies");

        // The client refreshes once less than 60 seconds remain.
        await app.RevokeAllTokensAsync();
        await Task.Delay(TimeSpan.FromSeconds(65));

        var page = await browser.OpenAsync(AppFixture.Client + "/Home/Companies");
        if (page.Body.Contains("signin-oidc"))
            page = await browser.SubmitAsync(page);
        Assert.Equal(HttpStatusCode.OK, page.Status);
        Assert.Equal("/Home/Companies", page.Url.AbsolutePath);
    }

    // ---------- Protocol and API ----------

    [Fact]
    public async Task Tokens_work_with_api_userinfo_and_refresh()
    {
        using var browser = new Browser();
        var (code, verifier) = await GetCodeAsync(browser);
        var (status, tokens) = await RedeemCodeAsync(browser, code, verifier);
        Assert.Equal(HttpStatusCode.OK, status);
        var accessToken = tokens.GetProperty("access_token").GetString()!;

        // A JWE has five parts; the API can only read a signed JWT.
        Assert.Equal(3, accessToken.Split('.').Length);
        foreach (var url in new[] { AppFixture.Api + "/api/companies", CompanyUrl, CompanyUrl + "/employees" })
            Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Get, url, accessToken)).Status);

        var userinfo = await SendAsync(HttpMethod.Get, AppFixture.Idp + "/connect/userinfo", accessToken);
        Assert.Equal(HttpStatusCode.OK, userinfo.Status);
        Assert.Contains("Boulevard", userinfo.Body);

        var (refreshStatus, refreshed) = await TokenAsync(browser, new()
        {
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = tokens.GetProperty("refresh_token").GetString()!
        });
        Assert.Equal(HttpStatusCode.OK, refreshStatus);
        Assert.True(refreshed.TryGetProperty("access_token", out _));
    }

    [Theory]
    [InlineData("GET", "")]
    [InlineData("GET", "/c9d4c053-49b6-410c-bc78-2d54a9991870")]
    [InlineData("GET", "/c9d4c053-49b6-410c-bc78-2d54a9991870/employees")]
    [InlineData("POST", "")]
    [InlineData("DELETE", "/c9d4c053-49b6-410c-bc78-2d54a9991870")]
    public async Task Api_rejects_anonymous_requests(string method, string path)
    {
        var response = await SendAsync(new HttpMethod(method), AppFixture.Api + "/api/companies" + path);
        Assert.Equal(HttpStatusCode.Unauthorized, response.Status);
    }

    [Fact]
    public async Task Authorization_code_cannot_be_reused()
    {
        using var browser = new Browser();
        var (code, verifier) = await GetCodeAsync(browser);
        Assert.Equal(HttpStatusCode.OK, (await RedeemCodeAsync(browser, code, verifier)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await RedeemCodeAsync(browser, code, verifier)).Status);
    }

    [Fact]
    public async Task Wrong_pkce_verifier_or_client_secret_is_rejected()
    {
        using var browser = new Browser();
        var (code, _) = await GetCodeAsync(browser);
        Assert.Equal(HttpStatusCode.BadRequest, (await RedeemCodeAsync(browser, code, new string('x', 50))).Status);

        var (status, _) = await TokenAsync(browser, new()
        {
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = "garbage",
            ["client_secret"] = "wrong"
        });
        Assert.Equal(HttpStatusCode.Unauthorized, status);
    }

    [Theory]
    [InlineData("code_challenge", null)]
    [InlineData("redirect_uri", "https://evil.example/callback")]
    public async Task Invalid_authorization_request_is_rejected(string parameter, string? value)
    {
        using var browser = new Browser();
        var page = await browser.OpenAsync(AuthorizeUrl("challenge", (parameter, value)));
        Assert.Equal(HttpStatusCode.BadRequest, page.Status);
    }

    [Fact]
    public async Task Denying_consent_returns_access_denied()
    {
        using var browser = new Browser();
        var (_, challenge) = Pkce();
        var login = await browser.OpenAsync(AuthorizeUrl(challenge, ("prompt", "consent")), stopAt: Callback);
        var consent = await LoginAsync(browser, login, Admin, AdminPassword, stopAt: Callback);
        var result = await browser.SubmitAsync(consent, new() { ["submit.Deny"] = "deny" }, Callback);
        Assert.Equal("access_denied", HttpUtility.ParseQueryString(result.Url.Query)["error"]);
    }

    [Theory]
    [InlineData("//evil.example/path")]
    [InlineData("https://evil.example/path")]
    public async Task Login_does_not_redirect_to_another_site(string returnUrl)
    {
        using var browser = new Browser();
        var login = await browser.OpenAsync(
            $"{AppFixture.Idp}/Account/Login?returnUrl={Uri.EscapeDataString(returnUrl)}");
        var result = await LoginAsync(browser, login, Admin, AdminPassword, stopAt: "https://evil.example");
        Assert.Equal("localhost", result.Url.Host);
    }

    [Fact]
    public async Task Idp_restarts_on_an_existing_database()
    {
        await app.RestartIdpAsync();
    }

    // ---------- Helpers ----------

    internal static Task<Page> LoginAsync(Browser browser, Page page, string user, string password, string? stopAt = null) =>
        browser.SubmitAsync(page, new()
        {
            ["Input.Username"] = user,
            ["Input.Password"] = password,
            ["Input.Button"] = "login"
        }, stopAt);

    internal static async Task SignInToClientAsync(Browser browser, string user, string password)
    {
        var page = await browser.OpenAsync(AppFixture.Client + "/Auth/Login");
        page = await LoginAsync(browser, page, user, password);
        // Consent is only asked the first time.
        if (page.Body.Contains("submit.Accept"))
            page = await browser.SubmitAsync(page, new() { ["submit.Accept"] = "accept" });
        if (page.Body.Contains("signin-oidc"))
            page = await browser.SubmitAsync(page);

        Assert.Equal(HttpStatusCode.OK, page.Status);
        Assert.StartsWith(AppFixture.Client, page.Url.AbsoluteUri);
    }

    internal static async Task AssertOpensAsync(Browser browser, string path)
    {
        var page = await browser.OpenAsync(AppFixture.Client + path);
        Assert.Equal(HttpStatusCode.OK, page.Status);
        Assert.Equal(path, page.Url.AbsolutePath);
    }

    internal static (string Verifier, string Challenge) Pkce()
    {
        var verifier = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var challenge = Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return (verifier, challenge);
    }

    internal static string AuthorizeUrl(string challenge, params (string Name, string? Value)[] overrides)
    {
        var parameters = new Dictionary<string, string?>
        {
            ["client_id"] = ClientId,
            ["redirect_uri"] = Callback,
            ["response_type"] = "code",
            ["scope"] = "openid profile address roles country companyemployeeapi.scope offline_access",
            ["code_challenge"] = challenge,
            ["code_challenge_method"] = "S256"
        };
        foreach (var (name, value) in overrides)
            parameters[name] = value;

        return AppFixture.Idp + "/connect/authorize?" + string.Join('&', parameters
            .Where(p => p.Value is not null)
            .Select(p => $"{p.Key}={Uri.EscapeDataString(p.Value!)}"));
    }

    internal static async Task<(string Code, string Verifier)> GetCodeAsync(Browser browser)
    {
        var (verifier, challenge) = Pkce();
        var page = await browser.OpenAsync(AuthorizeUrl(challenge), stopAt: Callback);
        if (page.Url.AbsolutePath == "/Account/Login")
            page = await LoginAsync(browser, page, Admin, AdminPassword, Callback);
        if (page.Body.Contains("submit.Accept"))
            page = await browser.SubmitAsync(page, new() { ["submit.Accept"] = "accept" }, Callback);

        var code = HttpUtility.ParseQueryString(page.Url.Query)["code"];
        Assert.NotNull(code);
        return (code, verifier);
    }

    internal static Task<(HttpStatusCode Status, JsonElement Json)> RedeemCodeAsync(Browser browser, string code, string verifier) =>
        TokenAsync(browser, new()
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = Callback,
            ["code_verifier"] = verifier
        });

    internal static async Task<(HttpStatusCode Status, JsonElement Json)> TokenAsync(Browser browser, Dictionary<string, string> form)
    {
        form.TryAdd("client_id", ClientId);
        form.TryAdd("client_secret", ClientSecret);
        var page = await browser.OpenAsync(AppFixture.Idp + "/connect/token", form);
        return (page.Status, JsonSerializer.Deserialize<JsonElement>(page.Body));
    }

    internal static async Task<(HttpStatusCode Status, string Body)> SendAsync(HttpMethod method, string url, string? token = null)
    {
        using var http = new HttpClient(Browser.CreateHandler());
        using var request = new HttpRequestMessage(method, url);
        if (token is not null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (method == HttpMethod.Post)
            request.Content = new StringContent("{}", Encoding.UTF8, "application/json");

        using var response = await http.SendAsync(request);
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }
}
