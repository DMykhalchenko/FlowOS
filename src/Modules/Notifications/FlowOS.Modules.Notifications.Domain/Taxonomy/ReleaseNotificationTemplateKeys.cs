// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Domain.Taxonomy;

// #6976 — the role-scoped in-app note a user gets when a release window's changelog is published for an
// audience they belong to (ReleaseNotePublished, docs/process/project-management/changelog.md). Lives in
// Domain for the same reason the other template-key catalogs do: the classification catalog
// (NotificationTaxonomy) and the Web handler that dispatches it share ONE string and cannot drift onto
// different ones, and an unregistered key would fall silently through to the generic in-app title.
public static class ReleaseNotificationTemplateKeys
{
    public const string ReleasePublished = "platform.release_published";
}
