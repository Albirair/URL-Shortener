using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using URLShortener.Contracts;
using URLShortener.WebApp.Components.Account;
namespace URLShortener.WebApp.Components.Pages;
[Authorize]
public partial class CreateUrl
{
	private string? errorMessage;
	[SupplyParameterFromForm]
	private InputModel Input { get; set; } = default!;
	[Inject]
	private IHttpClientFactory HttpClientFactory { get; set; } = default!;
	[Inject]
	private IdentityRedirectManager RedirectManager { get; set; } = default!;
	protected override void OnInitialized() => Input ??= new InputModel();
	private async Task CreateAsync()
	{
		using var client = HttpClientFactory.CreateClient("gateway");
		using var request = new HttpRequestMessage(HttpMethod.Post, "/api/urls")
		{
			Content = JsonContent.Create(new ShortenUrlRequest { OriginalUrl = Input.OriginalUrl })
		};
		request.Headers.Add("Idempotency-Key", Input.IdempotencyKey);
		using var response = await client.SendAsync(request);
		if (response.StatusCode == System.Net.HttpStatusCode.Created)
		{
			RedirectManager.RedirectTo("/urls");
			return;
		}
		errorMessage = $"Could not create the short URL (HTTP {(int)response.StatusCode}).";
	}
	private sealed class InputModel
	{
		[Required]
		[MaxLength(2048)]
		[ValidHttpUrl]
		public string OriginalUrl { get; set; } = string.Empty;
		[Required]
		public string IdempotencyKey { get; set; } = Guid.NewGuid().ToString("N");
	}
}