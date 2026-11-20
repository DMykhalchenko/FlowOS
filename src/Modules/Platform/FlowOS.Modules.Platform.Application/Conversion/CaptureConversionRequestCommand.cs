// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.Modules.Platform.Domain.Conversion;

namespace FlowOS.Modules.Platform.Application.Conversion;

/// <summary>An application from the board's form (DEC-312): the role, the space's name, a phone or a Telegram handle, the city.</summary>
public sealed record CaptureConversionRequestCommand(
    ConversionLeadRole Role,
    string? SpaceName,
    string? Contact,
    string? City,
    AttributionInfo? Attribution);
