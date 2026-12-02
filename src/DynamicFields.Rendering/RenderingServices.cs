using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using soft.square.net.DynamicFields.Rendering.Catalog;

namespace soft.square.net.DynamicFields.Rendering;

/// <summary>Registering the renderer in a host.</summary>
public static class RenderingServices
{
    /// <summary>
    /// <see cref="DisplayPageRenderer"/> (servers) and, for <c>&lt;FieldDisplay&gt;</c>, the DynamicFields API as the
    /// catalog source through the named HttpClient <paramref name="httpClient"/> (the host sets its base address, tenant and
    /// token). <paramref name="tenant"/> keys the display cache.
    /// </summary>
    public static IServiceCollection AddDynamicFieldsRendering(this IServiceCollection services, string? httpClient = null,
        Func<IServiceProvider, string?>? tenant = null)
    {
        services.TryAddScoped<DisplayPageRenderer>();
        if (httpClient is not null)
            services.TryAddScoped<IRenderCatalogSource>(sp => new HttpRenderCatalogSource(
                sp.GetRequiredService<IHttpClientFactory>().CreateClient(httpClient),
                tenant is null ? null : () => tenant(sp)));
        return services;
    }
}
