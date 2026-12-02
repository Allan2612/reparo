using System.Globalization;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Reparo.Web.Infrastructure;

/// <summary>
/// Money comes from &lt;input type="number"&gt;, which always posts "15000.50" whatever the page language.
/// The es-CR culture reads the comma as the decimal separator, so the default binder would reject it.
/// </summary>
public sealed class InvariantDecimalBinder : IModelBinder
{
    public Task BindModelAsync(ModelBindingContext context)
    {
        var value = context.ValueProvider.GetValue(context.ModelName);
        if (value == ValueProviderResult.None) return Task.CompletedTask;
        context.ModelState.SetModelValue(context.ModelName, value);

        var text = value.FirstValue?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            if (context.ModelType == typeof(decimal))
                context.ModelState.TryAddModelError(context.ModelName, "Escriba un monto.");
            return Task.CompletedTask;
        }

        if (decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount))
            context.Result = ModelBindingResult.Success(amount);
        else
            context.ModelState.TryAddModelError(context.ModelName, "Escriba un monto válido, por ejemplo 15000.50.");
        return Task.CompletedTask;
    }
}

public sealed class InvariantDecimalBinderProvider : IModelBinderProvider
{
    public IModelBinder? GetBinder(ModelBinderProviderContext context) =>
        context.Metadata.UnderlyingOrModelType == typeof(decimal) ? new InvariantDecimalBinder() : null;
}
