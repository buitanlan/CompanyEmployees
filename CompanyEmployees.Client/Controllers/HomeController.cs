using System.Diagnostics;
using System.Net;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using CompanyEmployees.Client.Handlers;
using CompanyEmployees.Client.Models;
using IdentityModel.Client;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace CompanyEmployees.Client.Controllers;

public class HomeController : Controller
{
    private readonly ILogger<HomeController> _logger;
    private readonly IHttpClientFactory _httpClientFactory; 


    public HomeController(ILogger<HomeController> logger, IHttpClientFactory httpClientFactory)
    {
        _logger = logger;
        _httpClientFactory = httpClientFactory;
    }

    public IActionResult Index()
    {
        return View();
    }

    [Authorize(Policy = "CanCreateAndModifyData")]
    public async Task<IActionResult> Privacy()
    {
        var idpClient = _httpClientFactory.CreateClient("IDPClient"); 
        var metaDataResponse = await idpClient.GetDiscoveryDocumentAsync(); 
 
        var accessToken = await 
            HttpContext.GetTokenAsync(OpenIdConnectParameterNames.AccessToken); 
 
        // This client renews an expired access token before calling the IDP.
        var userInfoClient = _httpClientFactory.CreateClient("UserInfoClient");
        var response = await userInfoClient.GetUserInfoAsync(new UserInfoRequest 
        { 
            Address = metaDataResponse.UserInfoEndpoint, 
            Token = accessToken 
        }); 
 
        if (HttpContext.Items.ContainsKey(BearerTokenHandler.SessionExpiredKey))
            return Challenge(new AuthenticationProperties { RedirectUri = "/Home/Privacy" });

        if (response.IsError) 
        { 
            throw new Exception("Problem while fetching data from the UserInfo endpoint", 
                response.Exception); 
        } 
 
        var addressClaim = response.Claims.FirstOrDefault(c => c.Type.Equals("address")); 
 
        User.AddIdentity(new ClaimsIdentity(new List<Claim> { new(addressClaim.Type, addressClaim.Value) })); 
        return View();
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
    
    [Authorize]
    public async Task<IActionResult> Companies() 
    { 
        var httpClient = _httpClientFactory.CreateClient("APIClient"); 
 
        var response = await httpClient.GetAsync("api/companies").ConfigureAwait(false);

        if (response.IsSuccessStatusCode)
        {
            var companiesString = await response.Content.ReadAsStringAsync();
            var companies = JsonSerializer.Deserialize<List<CompanyViewModel>>(companiesString,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true});

            return View(companies);
        }

        if (HttpContext.Items.ContainsKey(BearerTokenHandler.SessionExpiredKey))
            return Challenge(new AuthenticationProperties { RedirectUri = "/Home/Companies" });

        if(response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized)
        {
            return RedirectToAction("AccessDenied", "Auth");
        }
        throw new Exception("There is a problem accessing the Companies API");
    }

    public IActionResult Edit()
    {
        throw new NotImplementedException();
    }

    public IActionResult Delete()
    {
        throw new NotImplementedException();
    }

    public IActionResult Details()
    {
        throw new NotImplementedException();
    }

    public IActionResult Create()
    {
        throw new NotImplementedException();
    }

}
