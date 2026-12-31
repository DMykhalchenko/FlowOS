// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Privacy;

/// <param name="At">When it was asked for, or answered once it is not open.</param>
public sealed record MyPrivacyRequest(MyPrivacyRequestState State, DateTimeOffset At);
