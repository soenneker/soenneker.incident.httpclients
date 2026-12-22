using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Soenneker.Dtos.HttpClientOptions;
using Soenneker.Incident.HttpClients.Abstract;
using Soenneker.Utils.HttpClientCache.Abstract;

namespace Soenneker.Incident.HttpClients;

public sealed class IncidentOpenApiHttpClient(IHttpClientCache httpClientCache, IConfiguration configuration) : IIncidentOpenApiHttpClient
{
    private static readonly Uri _defaultAddress = new("https://api.incident.io/");
    private volatile Uri? _validatedAddress;
    private string? _httpClientCacheKey;

    public ValueTask<HttpClient> Get(CancellationToken cancellationToken = default)
    {
        string? configuredUrl = configuration["Incident:ClientBaseUrl"];
        Uri? baseAddress = configuredUrl is null ? _defaultAddress : _validatedAddress;
        if (configuredUrl is not null && (baseAddress is null || baseAddress.OriginalString != configuredUrl))
        {
            if (!Uri.TryCreate(configuredUrl, UriKind.Absolute, out baseAddress) ||
                baseAddress.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(baseAddress.UserInfo) ||
                !string.IsNullOrEmpty(baseAddress.Query) || !string.IsNullOrEmpty(baseAddress.Fragment))
                throw new InvalidOperationException("Incident:ClientBaseUrl must be an absolute HTTPS API base URL without credentials, query, or fragment.");

            _validatedAddress = baseAddress;
        }

        return httpClientCache.Get(Volatile.Read(ref _httpClientCacheKey) ?? InitializeCacheKey(), baseAddress!, static address => new HttpClientOptions
        {
            BaseAddress = ReferenceEquals(address, _defaultAddress) ? address : new Uri(address.AbsoluteUri.TrimEnd('/') + "/"),
            DefaultRequestHeaders = new Dictionary<string, string> { ["Accept"] = "application/json" }
        }, cancellationToken);
    }

    private string InitializeCacheKey()
    {
        Span<byte> bytes = stackalloc byte[16];
        Guid.NewGuid().TryWriteBytes(bytes);
        string key = System.Buffers.Text.Base64Url.EncodeToString(bytes);
        return Interlocked.CompareExchange(ref _httpClientCacheKey, key, null) ?? key;
    }

    public void Dispose()
    {
        if (Volatile.Read(ref _httpClientCacheKey) is { } key)
            httpClientCache.RemoveSync(key);
    }

    public ValueTask DisposeAsync()
    {
        return Volatile.Read(ref _httpClientCacheKey) is { } key ? httpClientCache.Remove(key) : default;
    }
}
