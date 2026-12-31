// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Help;

namespace FlowOS.App.PlatformServices;

// The app carries no help articles, so the «?» key of the library's page head finds none and is not drawn.
internal sealed class ShellHelp : IHelpCatalogue
{
    public IReadOnlyList<HelpArticle> All => [];

    public IReadOnlyList<string> Failed => [];

    public HelpArticle? Find(string slug) => null;

    public IReadOnlyList<HelpArticle> OfRole(HelpRole role) => [];

    public HelpArticle? ForRoute(string path) => null;

    public IReadOnlyList<HelpArticle> Search(string query) => [];
}
