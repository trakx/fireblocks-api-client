using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Newtonsoft.Json.Linq;
using Trakx.Common.ApiClient;
using Trakx.Common.Configuration;
using Trakx.Common.DateAndTime;
using Trakx.Fireblocks.ApiClient.TravelRule;
using Trakx.Fireblocks.ApiClient.Utils;

namespace Trakx.Fireblocks.ApiClient;

/// <summary>
/// Extension methods for adding the Fireblocks API client to the service collection.
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// Add the Fireblocks API client to the service collection.
    /// </summary>
    public static IServiceCollection AddFireblocksClient(this IServiceCollection services, IConfiguration configuration)
    {
        var apiConfiguration = configuration.GetConfiguration<FireblocksApiConfiguration>();
        return AddFireblocksClient(services, apiConfiguration);
    }

    /// <inheritdoc cref="AddFireblocksClient(IServiceCollection, IConfiguration)" />
    public static IServiceCollection AddFireblocksClient(this IServiceCollection services, FireblocksApiConfiguration apiConfiguration)
    {
        services.AddSingleton(apiConfiguration);
        services.AddSingleton<IDateTimeProvider, DateTimeProvider>();
        services.AddSingleton<IBearerCredentialsProvider, BearerCredentialsProvider>();
        services.AddSingleton<IFireblocksCredentialsProvider, ApiKeyCredentialsProvider>();
        services.AddSingleton<IClientConfigurator, ClientConfigurator>();
        services.AddSingleton<IFireblocksApiClientsFactory, FireblocksApiClientsFactory>();
        services.AddSingleton<IRsaEncryptionService, RsaEncryptionService>();
        services.AddSingleton<IBinanceTravelRuleService, BinanceTravelRuleService>();

        services.AddApiClientsOfBaseTypeWithHttpClient<IFireblocksApiClientBase>(
            new ApiClientWithHttpClientRetryOptions
            {
                RetryCount = apiConfiguration.MaxRetryCount,
                MedianFirstRetryDelayMillis = apiConfiguration.InitialRetryDelayInMilliseconds,
                FastFirst = false,
                OnRetry = async context =>
                {
                    context.Request.Options.TryGetValue(AuthorisedClient.CredentialsProviderKey, out var credentialsProvider);
                    await credentialsProvider!.AddCredentialsAsync(context.Request);
                },
                RetryUnsafeRequest = IsSafeToRepeat
            },
            apiConfiguration.BaseUrl);

        return services;
    }

    /// <summary>
    /// The fee estimation only reads data, and Fireblocks rejects a second transaction with the same external id.
    /// Any other request that writes, like a transaction without an external id, could be executed twice.
    /// </summary>
    private static bool IsSafeToRepeat(HttpRequestMessage request)
    {
        if (request.Method != HttpMethod.Post) return false;

        var path = request.RequestUri!.AbsolutePath;
        if (path.EndsWith("/transactions/estimate_fee")) return true;
        if (!path.EndsWith("/transactions")) return false;

        var body = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
        var externalTxId = JObject.Parse(body).Value<string>("externalTxId");
        return !string.IsNullOrEmpty(externalTxId);
    }
}