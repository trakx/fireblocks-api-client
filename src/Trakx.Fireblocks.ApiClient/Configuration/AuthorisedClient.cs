using System.Text;
using Trakx.Common.ApiClient;

namespace Trakx.Fireblocks.ApiClient;

internal abstract class AuthorisedClient(IClientConfigurator clientConfigurator)
{
    /// <summary>
    /// The credentials that signed the request, so that a retry is signed with the same ones.
    /// </summary>
    internal static readonly HttpRequestOptionsKey<ICredentialsProvider> CredentialsProviderKey = new("Trakx.Fireblocks.CredentialsProvider");

    internal readonly ICredentialsProvider CredentialsProvider = clientConfigurator.CredentialProvider;

    protected Task PrepareRequestAsync(HttpClient client, HttpRequestMessage request, string url, CancellationToken cancellationToken)
    {
        CredentialsProvider.AddCredentials(request);
        request.Options.Set(CredentialsProviderKey, CredentialsProvider);
        return Task.CompletedTask;
    }

    protected Task PrepareRequestAsync(HttpClient client, HttpRequestMessage request, StringBuilder urlBuilder, CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    protected Task ProcessResponseAsync(HttpClient client_, HttpResponseMessage response_, CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}