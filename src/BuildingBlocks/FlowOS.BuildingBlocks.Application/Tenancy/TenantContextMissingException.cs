namespace FlowOS.BuildingBlocks.Application.Tenancy;

public sealed class TenantContextMissingException : InvalidOperationException
{
    public const string DefaultErrorCode = "tenant.context_required";

    public TenantContextMissingException(string errorCode = DefaultErrorCode)
        : base(errorCode)
    {
        ErrorCode = errorCode;
    }

    public string ErrorCode { get; }
}
