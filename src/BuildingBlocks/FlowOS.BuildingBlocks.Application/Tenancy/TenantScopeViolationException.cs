namespace FlowOS.BuildingBlocks.Application.Tenancy;

public sealed class TenantScopeViolationException : InvalidOperationException
{
    public const string DefaultErrorCode = "tenant.isolation_violation";

    public TenantScopeViolationException(string errorCode = DefaultErrorCode)
        : base(errorCode)
    {
        ErrorCode = errorCode;
    }

    public TenantScopeViolationException() : base()
    {
    }

    public TenantScopeViolationException(string? message, Exception? innerException) : base(message, innerException)
    {
    }

    public string ErrorCode { get; }
}
