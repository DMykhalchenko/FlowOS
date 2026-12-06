// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Domain.SignInProviders;

namespace FlowOS.Modules.Platform.Application.SignInProviders;

public sealed record MarkSignInProviderVerifiedCommand(OperatorContext Operator, SignInProviderKind Provider, string Reason);

public sealed record WithdrawSignInProviderVerificationCommand(OperatorContext Operator, SignInProviderKind Provider, string Reason);
