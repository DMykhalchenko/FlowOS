// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Application.Zoom;

// A typed outcome of a call to Zoom. The code is ours (a short machine word), never Zoom's free text.
public sealed class ZoomApiException : Exception
{
    public ZoomApiFailure Failure { get; }
    public string Code { get; }

    public ZoomApiException(ZoomApiFailure failure, string code, Exception? inner = null)
        : base($"zoom.api.{code}", inner)
    {
        Failure = failure;
        Code = code;
    }

    // The standard constructors exist because the BCL exception convention (RCS1194) requires them; only the typed one above is used.
    public ZoomApiException()
        : this(ZoomApiFailure.Unknown, "unspecified")
    {
    }

    public ZoomApiException(string message)
        : this(ZoomApiFailure.Unknown, message)
    {
    }

    public ZoomApiException(string message, Exception innerException)
        : this(ZoomApiFailure.Unknown, message, innerException)
    {
    }
}
