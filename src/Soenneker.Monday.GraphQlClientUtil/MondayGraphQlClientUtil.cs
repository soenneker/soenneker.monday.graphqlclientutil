using System;
using System.Collections.Concurrent;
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
    private const string _defaultBaseUrl = "https://api.monday.com/v2";
    private static readonly Tuple<string, string> _defaultEndpoint = Tuple.Create(_defaultBaseUrl, _defaultBaseUrl.TrimEnd('/'));
    private volatile Tuple<string, string>? _primaryEndpoint = _defaultEndpoint;
    private ConcurrentDictionary<string, string>? _otherEndpoints;
    private readonly SingletonKeyDictionary<(string ApiKey, string BaseUrl), MondayGraphQlClient> _clients;
    private readonly IConfiguration _configuration;
    private readonly string _baseUrl;

    public MondayGraphQlClientUtil(IMondayGraphQlHttpClient httpClientUtil, IConfiguration configuration)
    {
        _configuration = configuration;
        _baseUrl = configuration["Monday:ClientBaseUrl"] ?? _defaultBaseUrl;
        _clients = new SingletonKeyDictionary<(string ApiKey, string BaseUrl), MondayGraphQlClient>();
        _clients.SetInitialization(httpClientUtil, CreateClient);
    }

    private static ValueTask<MondayGraphQlClient> CreateClient(IMondayGraphQlHttpClient httpClientUtil,
        (string ApiKey, string BaseUrl) connectionKey, CancellationToken cancellationToken)
    {
        (string apiKey, string baseUrl) = connectionKey;
        ValueTask<HttpClient> pending = httpClientUtil.Get(apiKey, baseUrl, cancellationToken);
        return pending.IsCompletedSuccessfully
            ? new ValueTask<MondayGraphQlClient>(new MondayGraphQlClient(new GraphQlHttpClient(pending.Result)))
            : AwaitClient(pending);
    }

    private static async ValueTask<MondayGraphQlClient> AwaitClient(ValueTask<HttpClient> pending) =>
        new MondayGraphQlClient(new GraphQlHttpClient(await pending));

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
        Tuple<string, string>? endpoint = _primaryEndpoint;
        string normalized = endpoint?.Item1 == baseUrl ? endpoint.Item2 : NormalizeEndpoint(baseUrl, endpoint);
        return _clients.Get((apiKey, normalized), cancellationToken);
    }

    private static string Canonicalize(string baseUrl) => new Uri(baseUrl, UriKind.Absolute).AbsoluteUri.TrimEnd('/');

    private string NormalizeEndpoint(string baseUrl, Tuple<string, string>? previous)
    {
        if (baseUrl == _defaultBaseUrl)
            return _defaultEndpoint.Item2;

        // Keep single-endpoint providers free of extra cache storage.
        if (previous is null || ReferenceEquals(previous, _defaultEndpoint))
        {
            string normalized = Canonicalize(baseUrl);
            _primaryEndpoint = Tuple.Create(baseUrl, normalized);
            return normalized;
        }

        ConcurrentDictionary<string, string> cache = LazyInitializer.EnsureInitialized(ref _otherEndpoints,
            static () => new ConcurrentDictionary<string, string>(2, 7, StringComparer.Ordinal));
        if (cache.TryGetValue(baseUrl, out string? value))
            return value;

        value = Canonicalize(baseUrl);
        // Bound alternate spellings without taking a lock on cache hits.
        lock (cache)
        {
            if (cache.Count < 64)
                cache.TryAdd(baseUrl, value);
            else
                _primaryEndpoint = Tuple.Create(baseUrl, value);
        }

        return value;
    }

    public void Dispose()
    {
        _primaryEndpoint = null;
        _otherEndpoints = null;
        _clients.Dispose();
    }

    public ValueTask DisposeAsync()
    {
        _primaryEndpoint = null;
        _otherEndpoints = null;
        return _clients.DisposeAsync();
    }
}
