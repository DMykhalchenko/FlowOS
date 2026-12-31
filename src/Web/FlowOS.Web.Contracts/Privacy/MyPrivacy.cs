// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Privacy;

/// <summary>The person's requests about their own data. Of each kind the open one, else the last one an operator answered.</summary>
/// <param name="CopyReadyUntil">A file is ready and can be taken until then.</param>
public sealed record MyPrivacy(MyPrivacyRequest? Copy, DateTimeOffset? CopyReadyUntil, bool CorrectionOpen, MyPrivacyRequest? Deletion)
{
    /// <summary>Board PrivacyCorrection (D52-X84): the field takes up to 1000 characters.</summary>
    public const int MaxCorrectionLength = 1000;
}
