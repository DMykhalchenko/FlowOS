using FlowOS.Modules.Platform.Domain.Privacy;

namespace FlowOS.Tests.Unit.Platform.Application;

// DEC-303 (#7556): a deletion is completed only by walking its steps and executing it. Tests that need a COMPLETED request of
// either type, and are not about the steps, close it through this one door.
internal static class PrivacyRequestCompletion
{
    public static void CompleteForTest(this PrivacyRequest request, string by, string? note, DateTimeOffset at, string? artifactReference = null)
    {
        if (request.RequestType != PrivacyRequestType.AccountDeletion)
        {
            request.Complete(by, note, at, artifactReference);
            return;
        }

        request.ConfirmIdentity(by, at);
        request.RecordFound(by, at);
        request.RecordSpacesNotified(by, 0, 0, at);
        request.ExecuteDeletion(by, note, at);
    }
}
