// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.Modules.Integrations.Domain.Enums;

namespace FlowOS.Modules.Integrations.Infrastructure.AirAlarm;

/// <summary>
/// Reads the body of <c>/v2/iot/active_air_raid_alerts.json</c>: ONE string whose character position (0-based) is the region UID.
/// <c>N</c> none · <c>R</c> red · <c>Y</c> yellow · <c>P</c> partial (something INSIDE the unit, not the unit: a yellow quiet line, never an alarm) ·
/// a space where no UID is assigned. The provider's page calls the body «JSON containing a string» while its own example is bare,
/// so both are accepted (air-alarm-source-blueprint.md → what the providers' pages say).
/// <para>
/// Any other character makes the whole body unreadable (<see langword="null"/>): a provider that starts speaking a dialect FlowOS does not
/// know must give no state, not a half-read one.
/// </para>
/// </summary>
public static class AlertsInUaRegionString
{
    public static IReadOnlyDictionary<string, AlarmLevel>? Parse(string body)
    {
        var text = body.TrimEnd('\r', '\n');
        if (text.StartsWith('"'))
        {
            try
            {
                text = JsonSerializer.Deserialize<string>(text);
            }
            catch (JsonException)
            {
                return null;
            }
        }

        if (string.IsNullOrEmpty(text))
            return null;

        var levels = new Dictionary<string, AlarmLevel>(text.Length, StringComparer.Ordinal);
        for (var uid = 0; uid < text.Length; uid++)
        {
            AlarmLevel level;
            switch (text[uid])
            {
                case ' ':
                    continue;
                case 'N':
                    level = AlarmLevel.None;
                    break;
                case 'P':
                    level = AlarmLevel.Partial;
                    break;
                case 'Y':
                    level = AlarmLevel.Yellow;
                    break;
                case 'R':
                    level = AlarmLevel.Red;
                    break;
                default:
                    return null;
            }

            levels[uid.ToString(System.Globalization.CultureInfo.InvariantCulture)] = level;
        }

        return levels.Count == 0 ? null : levels;
    }
}
