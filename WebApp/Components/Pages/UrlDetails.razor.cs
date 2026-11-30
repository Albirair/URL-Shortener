using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using URLShortener.Contracts;
using URLShortener.WebApp.Components.Account;
namespace URLShortener.WebApp.Components.Pages;
[Authorize]
public partial class UrlDetails
{
	private UrlDetailsResponse? url;
	private string? errorMessage;
	[Parameter]
	public long Id { get; set; }
	[SupplyParameterFromForm]
	private DeleteModel Input { get; set; } = default!;
	[Inject]
	private IHttpClientFactory HttpClientFactory { get; set; } = default!;
	[Inject]
	private IdentityRedirectManager RedirectManager { get; set; } = default!;
	protected override void OnInitialized() => Input ??= new DeleteModel();
	protected override async Task OnInitializedAsync()
	{
		using var client = HttpClientFactory.CreateClient("gateway");
		using var response = await client.GetAsync($"/api/urls/{Id}");
		if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
		{
			RedirectManager.RedirectTo("/Account/Login?returnUrl=%2Furls");
			return;
		}
		if (!response.IsSuccessStatusCode)
		{
			errorMessage = response.StatusCode == System.Net.HttpStatusCode.NotFound
				? "This URL does not exist or is not owned by your account."
				: $"Could not load URL details (HTTP {(int)response.StatusCode}).";
			return;
		}
		url = await response.Content.ReadFromJsonAsync<UrlDetailsResponse>();
	}
	private async Task DeleteAsync()
	{
		using var client = HttpClientFactory.CreateClient("gateway");
		using var response = await client.DeleteAsync($"/api/urls/{Id}");
		if (response.IsSuccessStatusCode)
		{
			RedirectManager.RedirectTo("/urls");
			return;
		}
		errorMessage = $"Could not delete the URL (HTTP {(int)response.StatusCode}).";
	}
	private sealed class DeleteModel
	{
		public long Id { get; set; }
	}
}