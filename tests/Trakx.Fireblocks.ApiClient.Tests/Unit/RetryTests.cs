using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Trakx.Common.ApiClient.Exceptions;
using Trakx.Fireblocks.ApiClient.Utils;

namespace Trakx.Fireblocks.ApiClient.Tests.Unit;

public class RetryTests : CredentialsTestsBase
{
    private const string AccountApiKey = "account-api-key";
    private readonly ServerStub _server = new();
    private readonly IFireblocksApiClientsFactory _factory;

    public RetryTests(RsaKeyFixture fixture, ITestOutputHelper output) : base(fixture, output)
    {
        var services = new ServiceCollection();
        services.AddFireblocksClient(Configuration with { InitialRetryDelayInMilliseconds = 1, MaxRetryCount = 2 });
        services.ConfigureHttpClientDefaults(builder => builder.ConfigurePrimaryHttpMessageHandler(() => _server));
        _factory = services.BuildServiceProvider().GetRequiredService<IFireblocksApiClientsFactory>();
    }

    [Fact]
    public async Task A_retry_is_signed_again_with_the_credentials_of_the_client_that_sent_the_request()
    {
        await Call(CreateClient<IVaultsClient>().GetVaultAccountAsync("1"));

        _server.Requests.Should().HaveCount(3);
        _server.Requests.Should().AllSatisfy(request =>
        {
            request.ApiKeys.Should().Equal(AccountApiKey);
            request.Token.Subject.Should().Be(AccountApiKey);
        });
        _server.Requests.Select(request => request.Token.Payload["nonce"]).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public async Task A_transaction_with_an_external_id_is_retried_with_the_same_body()
    {
        await Call(CreateClient<ITransactionsClient>().CreateTransactionAsync(body: Transfer("external-id")));

        _server.Requests.Should().HaveCount(3);
        _server.Requests.Should().AllSatisfy(request => request.Body.Should().Contain("external-id"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task A_transaction_without_an_external_id_is_sent_only_once(string? externalTxId)
    {
        await Call(CreateClient<ITransactionsClient>().CreateTransactionAsync(body: Transfer(externalTxId)));

        _server.Requests.Should().ContainSingle();
    }

    [Fact]
    public async Task A_fee_estimation_is_retried()
    {
        await Call(CreateClient<ITransactionsClient>().EstimateTransactionFeeAsync(body: Transfer(externalTxId: null)));

        _server.Requests.Should().HaveCount(3);
    }

    [Fact]
    public async Task Other_requests_that_write_are_sent_only_once()
    {
        await Call(CreateClient<IVaultsClient>().CreateVaultAccountAsync(new CreateVaultAccountRequest { Name = "vault" }));

        _server.Requests.Should().ContainSingle();
    }

    private static TransactionRequest Transfer(string? externalTxId) => new()
    {
        Operation = TransactionOperation.TRANSFER,
        AssetId = "BTC",
        Amount = "1",
        Note = "externalTxId",
        ExternalTxId = externalTxId
    };

    private TClient CreateClient<TClient>() where TClient : IFireblocksApiClientBase =>
        _factory.CreateApiClient<TClient>(new FireblocksApiCredentialsConfiguration
        {
            ApiPubKey = AccountApiKey,
            ApiPrivateKey = RsaPrivatePcs8PrivateKey
        });

    private static async Task Call(Task call) => await FluentActions.Awaiting(() => call).Should().ThrowAsync<ApiException>();

    private sealed record ReceivedRequest(string[] ApiKeys, JwtSecurityToken Token, string? Body);

    /// <summary>Records each request and answers 500.</summary>
    private sealed class ServerStub : HttpMessageHandler
    {
        public List<ReceivedRequest> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(new ReceivedRequest(
                request.Headers.GetValues(ApiKeyCredentialsProvider.ApiKeyHeader).ToArray(),
                new JwtSecurityTokenHandler().ReadJwtToken(request.Headers.Authorization!.Parameter),
                request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken)));

            return new HttpResponseMessage(HttpStatusCode.InternalServerError)
            {
                Content = new StringContent("{}", Encoding.UTF8, "application/json")
            };
        }
    }
}
