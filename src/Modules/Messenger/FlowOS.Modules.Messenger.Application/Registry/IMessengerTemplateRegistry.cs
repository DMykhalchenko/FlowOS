namespace FlowOS.Modules.Messenger.Application.Registry;

// Platform-level, not per-tenant (#3707 — confirmed against meta-integration-blueprint.md's DEC-064:
// all tenants authorize through the ONE shared FlowOS Meta App, and Meta approves message templates
// against an App/WABA, not against an individual studio's Page — a studio has no Meta-side surface to
// register its own template on. A per-tenant table would model a choice no tenant actually has.
// Resolve returns null for an unknown/unapproved key so the caller reports TemplateNotApproved rather
// than sending a name Meta has never seen.
public interface IMessengerTemplateRegistry
{
    string? Resolve(string templateKey);
}
