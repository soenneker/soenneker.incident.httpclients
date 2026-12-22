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
    private readonly string _httpClientCacheKey = CreateCacheKey();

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

        return httpClientCache.Get(_httpClientCacheKey, baseAddress!, static address => new HttpClientOptions
        {
            BaseAddress = ReferenceEquals(address, _defaultAddress) ? address : new Uri(address.AbsoluteUri.TrimEnd('/') + "/"),
            DefaultRequestHeaders = new Dictionary<string, string> { ["Accept"] = "application/json" }
        }, cancellationToken);
    }

    private static string CreateCacheKey()
    {
        Span<byte> bytes = stackalloc byte[16];
        Guid.NewGuid().TryWriteBytes(bytes);
        return System.Buffers.Text.Base64Url.EncodeToString(bytes);
    }

    public void Dispose() => httpClientCache.RemoveSync(_httpClientCacheKey);

    public ValueTask DisposeAsync() => httpClientCache.Remove(_httpClientCacheKey);
}
