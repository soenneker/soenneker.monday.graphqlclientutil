using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Soenneker.Dictionaries.SingletonKeys;
using Soenneker.Extensions.Configuration;
using Soenneker.Monday.GraphQlClient;
using Soenneker.Monday.GraphQlClientUtil.Abstract;
using Soenneker.Monday.HttpClients.Abstract;

namespace Soenneker.Monday.GraphQlClientUtil;

/// <inheritdoc cref="IMondayGraphQlClientUtil" />
public sealed class MondayGraphQlClientUtil : IMondayGraphQlClientUtil
{
    private volatile Tuple<string, string>? _lastBaseUrl;
    private readonly SingletonKeyDictionary<(string ApiKey, string BaseUrl), MondayGraphQlClient> _clients;
    private readonly IMondayGraphQlHttpClient _httpClientUtil;
    private readonly IConfiguration _configuration;
    private readonly string _baseUrl;

    public MondayGraphQlClientUtil(IMondayGraphQlHttpClient httpClientUtil, IConfiguration configuration)
    {
        _httpClientUtil = httpClientUtil;
        _configuration = configuration;
        _baseUrl = configuration["Monday:ClientBaseUrl"] ?? "https://api.monday.com/v2";
        _clients = new SingletonKeyDictionary<(string ApiKey, string BaseUrl), MondayGraphQlClient>(CreateClient);
    }

    private async ValueTask<MondayGraphQlClient> CreateClient((string ApiKey, string BaseUrl) connectionKey, CancellationToken cancellationToken)
    {
        (string apiKey, string baseUrl) = connectionKey;
        HttpClient httpClient = await _httpClientUtil.Get(apiKey, baseUrl, cancellationToken);

        return new MondayGraphQlClient(new GraphQlHttpClient(httpClient));
    }

    public ValueTask<MondayGraphQlClient> Get(CancellationToken cancellationToken = default)
    {
        return Get(_configuration.GetStringStrict("Monday:ApiKey"), _baseUrl, cancellationToken);
    }

    public ValueTask<MondayGraphQlClient> Get(string apiKey, CancellationToken cancellationToken = default)
    {
        return Get(apiKey, _baseUrl, cancellationToken);
    }

    public ValueTask<MondayGraphQlClient> Get(string apiKey, string baseUrl, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(baseUrl);

        // Cache only URI normalization. Different credentials for the same endpoint share this work.
        Tuple<string, string>? url = _lastBaseUrl;
        if (url == null || url.Item1 != baseUrl)
        {
            string normalized = new Uri(baseUrl, UriKind.Absolute).AbsoluteUri.TrimEnd('/');
            _lastBaseUrl = url = Tuple.Create(baseUrl, normalized);
        }

        return _clients.Get((apiKey, url.Item2), cancellationToken);
    }

    public void Dispose()
    {
        _lastBaseUrl = null;
        _clients.Dispose();
    }

    public ValueTask DisposeAsync()
    {
        _lastBaseUrl = null;
        return _clients.DisposeAsync();
    }
}
