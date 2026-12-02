// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using Microsoft.Extensions.Options;

namespace FlowOS.Web.Analytics;

/// <inheritdoc />
internal sealed class ServerConversions(IOptions<Ga4Options> options, IDeferredWork deferred) : IServerConversions
{
    private readonly Ga4Options _options = options.Value;

    public bool TryCount(HttpContext http, string name, IReadOnlyDictionary<string, string>? parameters = null)
    {
        if (!_options.IsConfigured)
            return false;
        var visitor = Ga4Visitor.Read(http.Request.Cookies, _options.MeasurementId);
        if (visitor is null)
            return false;

        var conversion = new Ga4Conversion(visitor, name, (parameters ?? new Dictionary<string, string>()).ToDictionary(p => p.Key, p => (object)p.Value));
        deferred.Enqueue($"ga4:{name}", (services, ct) => services.GetRequiredService<Ga4ConversionSender>().SendAsync(conversion, ct));
        return true;
    }
}
