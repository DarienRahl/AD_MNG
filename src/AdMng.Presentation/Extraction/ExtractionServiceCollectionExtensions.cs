using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AdMng.Presentation.Extraction;

/// <summary>Registration of the value extraction (phase 4).</summary>
public static class ExtractionServiceCollectionExtensions
{
    /// <summary>The recipe library (one for the application) and the window's view model (one per window).</summary>
    public static IServiceCollection AddAdMngExtraction(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton<ExtractionRecipeLibrary>();
        services.TryAddTransient<ExtractValuesViewModel>();
        return services;
    }
}
