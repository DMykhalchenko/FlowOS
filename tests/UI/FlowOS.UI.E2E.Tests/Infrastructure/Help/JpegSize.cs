namespace FlowOS.UI.E2E.Tests.Infrastructure.Help;

/// <summary>The pixel size of a JPEG, read from its start-of-frame segment: what a screencast frame really holds, as opposed to the size the recording was asked for.</summary>
public static class JpegSize
{
    public static (int Width, int Height)? Read(ReadOnlySpan<byte> data)
    {
        if (data.Length < 4 || data[0] != 0xFF || data[1] != 0xD8)
            return null;

        var i = 2;
        while (i + 4 <= data.Length)
        {
            if (data[i] != 0xFF)
                return null;

            var marker = data[i + 1];
            if (marker == 0xFF)
            {
                i++;
                continue;
            }

            // SOF0–SOF15, without DHT (C4), JPG (C8) and DAC (CC), which share the range.
            if (marker is >= 0xC0 and <= 0xCF && marker is not (0xC4 or 0xC8 or 0xCC))
                return i + 9 <= data.Length ? ((data[i + 7] << 8) | data[i + 8], (data[i + 5] << 8) | data[i + 6]) : null;

            // The scan itself starts here: no frame header came before it.
            if (marker == 0xDA)
                return null;

            i += 2 + ((data[i + 2] << 8) | data[i + 3]);
        }

        return null;
    }
}
