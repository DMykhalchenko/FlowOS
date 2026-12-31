// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Feedback;

namespace FlowOS.Web.Support;

/// <summary>What a signed-in person writes to FlowOS from the app (#13942). Who they are is the server's to read. <paramref name="Screen"/> and <paramref name="Space"/> are where they came from, and the hand-over needs a space.</summary>
public sealed record FeedbackDraft(FeedbackKind Kind, string Message, string? Screen = null, Guid? Space = null, bool HandOver = false);
