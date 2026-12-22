// SPDX-License-Identifier: Apache-2.0
using System.Net;

namespace FlowOS.Client.Http;

// A refusal of the first-party API that has no domain code of its own: the status and the error word the server sent (ADR-0032 routes answer {"error": "..."}).
public sealed class FirstPartyApiException : Exception
{
    public FirstPartyApiException(HttpStatusCode status, string error)
        : base($"first_party_api.{error}")
    {
        Status = status;
        Error = error;
    }

    // The three standard constructors exist because the BCL exception convention (RCS1194) requires them; only the typed one above is used.
    public FirstPartyApiException()
        : this(HttpStatusCode.InternalServerError, "unknown")
    {
    }

    public FirstPartyApiException(string message)
        : base(message)
    {
        Status = HttpStatusCode.InternalServerError;
        Error = "unknown";
    }

    public FirstPartyApiException(string message, Exception innerException)
        : base(message, innerException)
    {
        Status = HttpStatusCode.InternalServerError;
        Error = "unknown";
    }

    public HttpStatusCode Status { get; }

    public string Error { get; }
}
