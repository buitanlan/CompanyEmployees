using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using static CompanyEmployees.IntegrationTests.OpenIddictFlowTests;

namespace CompanyEmployees.IntegrationTests;

/// <summary>Pins the HTTP contract of the API: status codes, bodies and media types.</summary>
[Collection("apps")]
public class ApiContractTests(AppFixture app)
{
    private const string Companies = AppFixture.Api + "/api/companies";

    [Fact]
    public async Task Company_and_employee_lifecycle()
    {
        using var api = await CreateClientAsync();

        var created = await api.PostAsync(Companies, Json("""
            {"name":"Contract Co","address":"1 Test Street","country":"VN",
             "employees":[{"name":"Ann","age":30,"position":"Dev"}]}
            """));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var company = await ReadAsync(created);
        Assert.Equal("1 Test Street VN", company.GetProperty("fullAddress").GetString());
        var companyUrl = $"{Companies}/{company.GetProperty("id").GetString()}";
        Assert.Equal(companyUrl, created.Headers.Location!.AbsoluteUri);
        Assert.Equal("Contract Co", (await ReadAsync(await api.GetAsync(companyUrl))).GetProperty("name").GetString());

        var employees = $"{companyUrl}/employees";
        Assert.Equal("Ann", (await ReadAsync(await api.GetAsync(employees)))[0].GetProperty("name").GetString());

        var added = await api.PostAsync(employees, Json("""{"name":"Bob","age":40,"position":"QA"}"""));
        Assert.Equal(HttpStatusCode.Created, added.StatusCode);
        var employeeUrl = $"{employees}/{(await ReadAsync(added)).GetProperty("id").GetString()}";
        Assert.Equal(employeeUrl, added.Headers.Location!.AbsoluteUri, ignoreCase: true);

        var updated = await api.PutAsync(employeeUrl, Json("""{"name":"Bobby","age":41,"position":"Lead"}"""));
        Assert.Equal(HttpStatusCode.NoContent, updated.StatusCode);

        var patched = await api.PatchAsync(employeeUrl, Patch("""[{"op":"replace","path":"/age","value":42}]"""));
        Assert.Equal(HttpStatusCode.NoContent, patched.StatusCode);
        var employee = await ReadAsync(await api.GetAsync(employeeUrl));
        Assert.Equal("Bobby", employee.GetProperty("name").GetString());
        Assert.Equal(42, employee.GetProperty("age").GetInt32());

        var invalidPatch = await api.PatchAsync(employeeUrl, Patch("""[{"op":"replace","path":"/age","value":10}]"""));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalidPatch.StatusCode);
        var badPath = await api.PatchAsync(employeeUrl, Patch("""[{"op":"replace","path":"/nope","value":1}]"""));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, badPath.StatusCode);

        var renamed = await api.PutAsync(companyUrl, Json("""{"name":"Renamed Co","address":"2 Test Street","country":"VN"}"""));
        Assert.Equal(HttpStatusCode.NoContent, renamed.StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await api.DeleteAsync(employeeUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await api.GetAsync(employeeUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await api.DeleteAsync(companyUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await api.GetAsync(companyUrl)).StatusCode);
    }

    [Fact]
    public async Task Company_collection_can_be_created_and_fetched()
    {
        using var api = await CreateClientAsync();

        var created = await api.PostAsync($"{Companies}/collection", Json("""
            [{"name":"First","address":"A","country":"VN"},{"name":"Second","address":"B","country":"VN"}]
            """));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(2, (await ReadAsync(await api.GetAsync(created.Headers.Location))).GetArrayLength());

        var mismatch = await api.GetAsync($"{Companies}/collection/({Guid.NewGuid()})");
        Assert.Equal(HttpStatusCode.BadRequest, mismatch.StatusCode);
    }

    [Fact]
    public async Task Errors_keep_their_shape()
    {
        using var api = await CreateClientAsync();

        var id = Guid.NewGuid();
        var missing = await api.GetAsync($"{Companies}/{id}");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        var error = await ReadAsync(missing);
        Assert.Equal(404, error.GetProperty("StatusCode").GetInt32());
        Assert.Contains(id.ToString(), error.GetProperty("Message").GetString());

        var invalid = await api.PostAsync(Companies, Json("""{"address":"x","employees":[{"name":"A","age":5,"position":"p"}]}"""));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalid.StatusCode);
        var errors = await ReadAsync(invalid);
        Assert.Equal("Company name is a required field.", errors.GetProperty("Name")[0].GetString());
        Assert.True(errors.TryGetProperty("Employees[0].Age", out _));

        var malformed = await api.PostAsync(Companies, Json("{"));
        Assert.Equal(HttpStatusCode.BadRequest, malformed.StatusCode);
    }

    [Theory]
    [InlineData("", null, "application/json")]
    [InlineData("", "*/*", "application/json")]
    [InlineData("", "application/json", "application/json")]
    [InlineData("", "text/xml", "text/xml")]
    [InlineData("", "application/xml", "application/xml")]
    [InlineData("", "text/csv", "text/csv")]
    [InlineData("/c9d4c053-49b6-410c-bc78-2d54a9991870", "text/csv", "text/csv")]
    public async Task Companies_are_content_negotiated(string path, string? accept, string expected)
    {
        using var api = await CreateClientAsync();
        var response = await GetAsync(api, Companies + path, accept);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(expected, response.Content.Headers.ContentType!.MediaType);
        var body = await response.Content.ReadAsStringAsync();
        if (expected.EndsWith("xml"))
            Assert.Contains("http://schemas.datacontract.org/2004/07/Shared.DataTransferObjects", body);
        Assert.Contains("Ltd", body);
    }

    [Fact]
    public async Task Unsupported_media_type_is_not_acceptable()
    {
        using var api = await CreateClientAsync();
        var response = await GetAsync(api, Companies, "image/png");
        Assert.Equal(HttpStatusCode.NotAcceptable, response.StatusCode);
    }

    [Fact]
    public async Task Employees_are_available_as_xml()
    {
        using var api = await CreateClientAsync();
        var response = await GetAsync(api, Companies + "/c9d4c053-49b6-410c-bc78-2d54a9991870/employees", "text/xml");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("ArrayOfEmployeeDto", await response.Content.ReadAsStringAsync());
    }

    private static Task<HttpResponseMessage> GetAsync(HttpClient api, string url, string? accept)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (accept is not null)
            request.Headers.TryAddWithoutValidation("Accept", accept);
        return api.SendAsync(request);
    }

    private static StringContent Json(string json) => new(json, Encoding.UTF8, "application/json");

    private static StringContent Patch(string json) => new(json, Encoding.UTF8, "application/json-patch+json");

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response) =>
        JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync());

    private static async Task<HttpClient> CreateClientAsync()
    {
        using var browser = new Browser();
        var (code, verifier) = await GetCodeAsync(browser);
        var (_, tokens) = await RedeemCodeAsync(browser, code, verifier);

        var api = new HttpClient(Browser.CreateHandler());
        api.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", tokens.GetProperty("access_token").GetString());
        return api;
    }
}
