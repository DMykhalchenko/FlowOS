// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Application.Tenancy;

public sealed class TenantContextMissingException : InvalidOperationException
{
    public const string DefaultErrorCode = "tenant.context_required";

    public TenantContextMissingException(string errorCode = DefaultErrorCode)
        : base(errorCode)
    {
        ErrorCode = errorCode;
    }

    public TenantContextMissingException() : this(DefaultErrorCode) { }

    public TenantContextMissingException(string? message, Exception? innerException)
        : base(message, innerException)
    {
        ErrorCode = message ?? DefaultErrorCode;
    }

    public string ErrorCode { get; }
}
