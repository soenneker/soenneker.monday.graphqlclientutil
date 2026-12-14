using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Soenneker.Monday.GraphQlClientUtil.Abstract;
using Soenneker.Monday.GraphQlClientUtil.Registrars;

namespace Soenneker.Monday.GraphQlClientUtil.Tests;

public sealed class ConnectionKeyTests
{
    [Test]
    public async Task LookupIncludesBothCredentialAndEndpoint(CancellationToken cancellationToken)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection().Build());
        services.AddMondayGraphQlClientUtilAsScoped();
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var util = scope.ServiceProvider.GetRequiredService<IMondayGraphQlClientUtil>();
        const string endpoint = "https://example.invalid/api";
        var client = await util.Get("first", endpoint, cancellationToken);
        if (!ReferenceEquals(client, await util.Get("first", endpoint + "/", cancellationToken)))
            throw new InvalidOperationException("Trailing slash changed the client.");
        if (ReferenceEquals(client, await util.Get("first", endpoint + "/v2", cancellationToken)))
            throw new InvalidOperationException("Endpoint change reused the client.");
        if (ReferenceEquals(client, await util.Get("second", endpoint, cancellationToken)))
            throw new InvalidOperationException("Key change reused the client.");
    }
}
