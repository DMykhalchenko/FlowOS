// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Infrastructure.DevicePush;

// net11 3.7 (#11872): the FCM gateway's settings, section «Notifications:DevicePush:Fcm». A class, not a record: a record prints every member in ToString, and
// ServiceAccountJson holds a private key. The owner creates the key (В5/В6) and places it in the secret store; it is configured when ProjectId and one of the two
// service-account members are set, and a host without them keeps «not configured» (nothing is sent, every token is kept).
public sealed class FcmOptions
{
    public const string SectionName = "Notifications:DevicePush:Fcm";

    public string? ProjectId { get; set; }

    // The service-account JSON itself, as the secret store holds it (one string).
    public string? ServiceAccountJson { get; set; }

    // Or a path to that file — for a developer's machine; the file is never tracked by git.
    public string? ServiceAccountPath { get; set; }

    public override string ToString() => nameof(FcmOptions);
}
