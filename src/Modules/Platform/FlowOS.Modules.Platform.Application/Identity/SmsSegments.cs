// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.Identity;

// D42-C4: the length of an SMS is counted in segments BEFORE it is sent, because the provider bills by the segment.
// A text that is all GSM-7 characters (Latin, digits, basic punctuation) is 160 per segment and 153 when it is split;
// any other character (every Cyrillic letter, the dash «—») makes it UCS-2: 70 per segment and 67 when split.
// An extension character of GSM-7 (`{ } [ ] ~ \ ^ | €`) costs two places; a character outside the basic plane costs two.
public static class SmsSegments
{
    private const string Gsm7Basic =
        "@£$¥èéùìòÇ\nØø\rÅåΔ_ΦΓΛΩΠΨΣΘΞ\u001bÆæßÉ !\"#¤%&'()*+,-./0123456789:;<=>?¡ABCDEFGHIJKLMNOPQRSTUVWXYZÄÖÑÜ§¿abcdefghijklmnopqrstuvwxyzäöñüà";

    private const string Gsm7Extension = "{}[]~\\^|€\f";

    public static SmsLength Measure(string text)
    {
        var gsm = 0;
        var isGsm = true;
        foreach (var c in text)
        {
            if (Gsm7Basic.Contains(c))
                gsm++;
            else if (Gsm7Extension.Contains(c))
                gsm += 2;
            else
            {
                isGsm = false;
                break;
            }
        }

        if (isGsm)
            return For(gsm, single: 160, multi: 153, isGsm: true);

        // UCS-2 counts UTF-16 code units, so a character outside the basic plane is already two of them.
        return For(text.Length, single: 70, multi: 67, isGsm: false);
    }

    private static SmsLength For(int units, int single, int multi, bool isGsm)
    {
        if (units == 0)
            return new SmsLength(0, 0, isGsm);

        var segments = units <= single ? 1 : (units + multi - 1) / multi;
        return new SmsLength(units, segments, isGsm);
    }
}

public readonly record struct SmsLength(int Units, int Segments, bool IsGsm7);
