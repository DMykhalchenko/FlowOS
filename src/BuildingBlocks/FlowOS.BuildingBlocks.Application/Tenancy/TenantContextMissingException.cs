namespace FlowOS.BuildingBlocks.Application.Tenancy;

public sealed class TenantContextMissingException : InvalidOperationException
{
    public const string DefaultErrorCode = "tenant.context_required";

    public TenantContextMissingException(string errorCode = DefaultErrorCode)
        : base(errorCode)
    {
        ErrorCode = errorCode;
    }

    public TenantContextMissingException() : base()
    {
    }

    public TenantContextMissingException(string? message, Exception? innerException) : base(message, innerException)
    {
    }

    public string ErrorCode { get; }
}
