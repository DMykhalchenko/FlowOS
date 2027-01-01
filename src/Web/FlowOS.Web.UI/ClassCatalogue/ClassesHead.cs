// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.ClassCatalogue;

/// <summary>What the head of the site's catalogue page is made of (#13990); the page itself is the library's.</summary>
public sealed record ClassesHead(ClassCatalogueResolution Resolution, ClassCataloguePageContent Content, string Title, string Description);
