// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.UI.E2E.Tests.Infrastructure.Clip;

/// <summary>The refusal of a take whose frames are not the picture the format promises: every frame is viewport times scale, or the run fails and no timeline is written.</summary>
public static class ClipFrameSize
{
    public static void Verify(ClipFormat format, IReadOnlyCollection<(int Width, int Height)?> sizes)
    {
        if (sizes.Count == 0)
            throw new InvalidOperationException("clip.no_frames: the recording delivered no frame");

        var expected = (format.FrameWidth, format.FrameHeight);
        var wrong = sizes.Where(s => s != expected).Distinct().ToList();
        if (wrong.Count != 0)
            throw new InvalidOperationException(
                $"clip.frame_size: expected {expected.FrameWidth}x{expected.FrameHeight} ({format.Width}x{format.Height} at scale {format.Scale}), got {string.Join(", ", wrong.Select(s => s is { } v ? $"{v.Width}x{v.Height}" : "unreadable"))}");
    }
}
