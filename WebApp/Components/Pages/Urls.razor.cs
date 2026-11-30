using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using URLShortener.Contracts;
using URLShortener.WebApp.Components.Account;
namespace URLShortener.WebApp.Components.Pages;
[Authorize]
public partial class Urls
{
	private List<UrlDetailsResponse>? urls;
	private string? errorMessage;
	[Inject]
	private IHttpClientFactory HttpClientFactory { get; set; } = default!;
	[Inject]
	private IdentityRedirectManager RedirectManager { get; set; } = default!;
	protected override async Task OnInitializedAsync()
	{
		using var client = HttpClientFactory.CreateClient("gateway");
		using var response = await client.GetAsync("/api/urls");
		if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
		{
			RedirectManager.RedirectTo("/Account/Login?returnUrl=%2Furls");
			return;
		}
		if (!response.IsSuccessStatusCode)
		{
			errorMessage = $"Could not load URLs (HTTP {(int)response.StatusCode}).";
			return;
		}
		urls = await response.Content.ReadFromJsonAsync<List<UrlDetailsResponse>>();
	}
}