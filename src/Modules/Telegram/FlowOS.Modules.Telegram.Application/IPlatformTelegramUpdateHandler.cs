// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Telegram.Application;

/// #4823 — the platform bot's counterpart to <see cref="ITelegramUpdateHandler"/>, and the whole
/// difference is the signature: **no <c>TenantId</c>** (ADR-0005, DEC-101). It is a separate interface
/// rather than a nullable-tenant widening of the existing one so that a tenant handler cannot be
/// registered on the platform pipeline by accident, and so the absence of a tenant is visible in the type
/// rather than discovered at runtime.
public interface IPlatformTelegramUpdateHandler
{
    bool CanHandle(TelegramUpdate update);

    Task HandleAsync(TelegramUpdate update, CancellationToken cancellationToken);
}
