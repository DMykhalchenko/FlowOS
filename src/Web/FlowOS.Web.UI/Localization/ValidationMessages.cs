// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Resources;

namespace FlowOS.Web.Localization;

/// <summary>
/// Strongly-typed accessor for localized data-annotation validation messages (epic #942, task #1018).
/// Public and static because data-annotation reflection (<c>ErrorMessageResourceType</c>) requires a
/// public type with public static string members. Backed by a <see cref="ResourceManager"/> whose base
/// name must match the embedded resx logical name <c>FlowOS.Web.Resources.Localization.ValidationMessages</c>.
/// Each property resolves against <see cref="CultureInfo.CurrentUICulture"/>, which RequestLocalization sets.
/// </summary>
public static class ValidationMessages
{
    private static readonly ResourceManager Rm =
        new("FlowOS.Web.Resources.Localization.ValidationMessages", typeof(ValidationMessages).Assembly);

    public static string FirstNameRequired => Rm.GetString(nameof(FirstNameRequired), CultureInfo.CurrentUICulture)!;
    public static string LastNameRequired => Rm.GetString(nameof(LastNameRequired), CultureInfo.CurrentUICulture)!;
    public static string EmailRequired => Rm.GetString(nameof(EmailRequired), CultureInfo.CurrentUICulture)!;
    public static string EmailInvalid => Rm.GetString(nameof(EmailInvalid), CultureInfo.CurrentUICulture)!;
    public static string TitleRequired => Rm.GetString(nameof(TitleRequired), CultureInfo.CurrentUICulture)!;
    public static string TitleMaxLength => Rm.GetString(nameof(TitleMaxLength), CultureInfo.CurrentUICulture)!;
    public static string SlugRequired => Rm.GetString(nameof(SlugRequired), CultureInfo.CurrentUICulture)!;
    public static string StartTimeRequired => Rm.GetString(nameof(StartTimeRequired), CultureInfo.CurrentUICulture)!;
    public static string EndTimeRequired => Rm.GetString(nameof(EndTimeRequired), CultureInfo.CurrentUICulture)!;
    public static string CapacityRequired => Rm.GetString(nameof(CapacityRequired), CultureInfo.CurrentUICulture)!;
    public static string NameRequired => Rm.GetString(nameof(NameRequired), CultureInfo.CurrentUICulture)!;
    public static string CategoryRequired => Rm.GetString(nameof(CategoryRequired), CultureInfo.CurrentUICulture)!;
    public static string PriceRequired => Rm.GetString(nameof(PriceRequired), CultureInfo.CurrentUICulture)!;
    public static string ValidityDaysRequired => Rm.GetString(nameof(ValidityDaysRequired), CultureInfo.CurrentUICulture)!;
    public static string NameMaxLength => Rm.GetString(nameof(NameMaxLength), CultureInfo.CurrentUICulture)!;
    public static string StockRequired => Rm.GetString(nameof(StockRequired), CultureInfo.CurrentUICulture)!;
    public static string HallNameMaxLength => Rm.GetString(nameof(HallNameMaxLength), CultureInfo.CurrentUICulture)!;
    public static string DisplayNameRequired => Rm.GetString(nameof(DisplayNameRequired), CultureInfo.CurrentUICulture)!;
    public static string DisplayNameMaxLength => Rm.GetString(nameof(DisplayNameMaxLength), CultureInfo.CurrentUICulture)!;
    public static string LocationRequired => Rm.GetString(nameof(LocationRequired), CultureInfo.CurrentUICulture)!;

    // {1} is the limit of the attribute that names this text.
    public static string MaxLength => Rm.GetString(nameof(MaxLength), CultureInfo.CurrentUICulture)!;
}
