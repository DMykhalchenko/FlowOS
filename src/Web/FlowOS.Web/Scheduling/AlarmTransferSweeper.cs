// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Places;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FlowOS.Web.Scheduling;

// #7347 / DEC-385 item 6 — moves a class whose alarm outlasted the space's threshold. Only «Пауза й укриття» has a threshold; a space that declared no shelter has none and
// keeps the pause, and a class with no studio runs by the default rule. Composed in Web because it spans Scheduling (the classes in an alarm) and Platform (the rule,
// through the BuildingBlocks contract), and no module may reference another (#1904). Factored out of the timer so it is directly testable.
public sealed class AlarmTransferSweeper
{
    private readonly IAlarmedSlotReader _alarmed;
    private readonly IShelterRuleQuery _rules;
    private readonly MoveAlarmedSlotHandler _move;
    private readonly AlarmTransferOptions _options;
    private readonly ILogger<AlarmTransferSweeper> _logger;

    public AlarmTransferSweeper(
        IAlarmedSlotReader alarmed, IShelterRuleQuery rules, MoveAlarmedSlotHandler move, IOptions<AlarmTransferOptions> options, ILogger<AlarmTransferSweeper> logger)
    {
        _alarmed = alarmed;
        _rules = rules;
        _move = move;
        _options = options.Value;
        _logger = logger;
    }

    // Returns the count moved this sweep. `now` is passed in so the threshold is testable.
    public async Task<int> SweepAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (!_options.Enabled)
            return 0;

        var moved = 0;
        foreach (var slot in await _alarmed.GetInAlarmAsync(cancellationToken).ConfigureAwait(false))
        {
            if (slot.AlarmSinceUtc is not { } since)
                continue;

            var rule = slot.TenantId is { } tenant
                ? await _rules.FindAsync(tenant, cancellationToken).ConfigureAwait(false)
                : _rules.DefaultForStudioLessClass;
            if (rule is not { Outcome: ShelterRuleOutcome.PauseAndShelter, TransferAfterMinutes: { } minutes } || now < since.AddMinutes(minutes))
                continue;

            try
            {
                await _move.HandleAsync(new MoveAlarmedSlotCommand(slot.TenantId, slot.Id), cancellationToken).ConfigureAwait(false);
                moved++;
            }
            catch (InvalidOperationException ex)
            {
                // The alarm ended between the read and the move, or the class was cancelled: nothing to move, and the next sweep re-reads.
                _logger.LogInformation("AlarmTransfer: class {SlotId} was not moved ({Reason}).", slot.Id.Value, ex.Message);
            }
        }

        return moved;
    }
}
