// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Application.Tenancy;

public sealed class TenantScopeViolationException : InvalidOperationException
{
    public const string DefaultErrorCode = "tenant.isolation_violation";

    public TenantScopeViolationException(string errorCode = DefaultErrorCode)
        : base(errorCode)
    {
        ErrorCode = errorCode;
    }

    public TenantScopeViolationException() : this(DefaultErrorCode) { }

    public TenantScopeViolationException(string? message, Exception? innerException)
        : base(message, innerException)
    {
        ErrorCode = message ?? DefaultErrorCode;
    }

    public string ErrorCode { get; }
}
