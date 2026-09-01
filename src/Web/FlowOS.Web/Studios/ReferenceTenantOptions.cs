// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Studios;

// #4871 — the «Синтез» reference studio's real-world facts (its host's name, address, telephone, her
// biography, and the studio's price list) used to live as literal strings in SyntezStudioFacts.cs. That
// meant every fork of the kernel, and every deployment that never runs the reference/production
// provisioning, shipped a named third party's full biography and commercial pricing as tracked source.
// Three reasons that is not fine even though she consented to publishing it as marketing on the studio's
// own storefront: (1) that consent controls HER site, not an unbounded set of fork holders with no
// relationship to her and no basis to keep processing it; (2) an employment history with dates and named
// institutions attached to a full name is a profile, not a contact card, and publishing it as marketing
// does not license replicating it as source code; (3) her price list is a third party's commercial
// information, and a competitor should read it from her site, not from this repository.
//
// So the FACTS move here — bound from configuration, supplied per deployment — and SyntezStudioFacts
// keeps only the STRUCTURE: which page has which blocks, in which order. `Required` throws rather than
// silently seeding an empty identity: unlike the public /pricing page (PricingCatalogueOptions), this
// composition is opt-in (the `reference` seed profile, or SyntezProductionProvisioner behind its own
// env-var gate) and never runs unless a deployer specifically asked for the reference studio, so an
// unconfigured deployment that DOES ask for it should fail loudly rather than publish a page with a
// literal "[not configured]" placeholder as a person's name.
public sealed class ReferenceTenantOptions
{
    public const string SectionName = "Studios:ReferenceTenant";

    public string? HostName { get; set; }
    public string? StreetAddress { get; set; }
    public string? Telephone { get; set; }

    public ReferenceTenantFounderBioOptions FounderBio { get; set; } = new();
    public ReferenceTenantContentOptions Content { get; set; } = new();

    /// <summary>Throws <c>syntez.reference_tenant_fact_missing:&lt;label&gt;</c> when <paramref name="value"/> is absent.</summary>
    internal static string Required(string? value, string label) =>
        !string.IsNullOrWhiteSpace(value)
            ? value
            : throw new InvalidOperationException($"syntez.reference_tenant_fact_missing:{label}");
}

/// <summary>The founder's biography, one config value per RichText block on her actor page.</summary>
public sealed class ReferenceTenantFounderBioOptions
{
    public string? Intro { get; set; }
    public string? MedicalEducation { get; set; }
    public string? ClinicalExperience { get; set; }
    public string? YogaPath { get; set; }
}

/// <summary>
/// The studio's own prose that carries its address or its price list — everything else on these pages
/// (headings, generic copy) stays in code, since it describes no one.
/// </summary>
public sealed class ReferenceTenantContentOptions
{
    /// <summary>«pro-prostir» intro paragraph — names the district and street.</summary>
    public string? SpaceIntro { get; set; }

    /// <summary>«pro-prostir» «Абонементи» paragraph — the trial-class price.</summary>
    public string? SpaceSubscriptionsNote { get; set; }

    /// <summary>«pershyi-vizyt» intro paragraph — the trial-class price again, phrased for a first visit.</summary>
    public string? FirstVisitIntro { get; set; }

    /// <summary>«tsiny» full price list paragraph.</summary>
    public string? PriceList { get; set; }
}
