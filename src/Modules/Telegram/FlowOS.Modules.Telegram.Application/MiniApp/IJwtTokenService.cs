using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Telegram.Application.MiniApp;

public interface IJwtTokenService
{
    string IssueMiniAppToken(TenantId tenantId, long telegramUserId, string? firstName, string? languageCode);
}
