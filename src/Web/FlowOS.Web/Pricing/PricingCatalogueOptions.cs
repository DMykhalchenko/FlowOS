// SPDX-License-Identifier: Apache-2.0
using Microsoft.Extensions.Options;

namespace FlowOS.Web.Pricing;

// Surfaces WHICH rule failed. A gate that only says "invalid configuration" sends the next person
// reading a startup crash back to the source to find out what it was checking.
public sealed class PricingCatalogueOptionsValidator : IValidateOptions<PricingCatalogueOptions>
{
    public ValidateOptionsResult Validate(string? name, PricingCatalogueOptions options)
    {
        var failures = options.Validate().ToArray();

        return failures.Length == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(failures);
    }
}
