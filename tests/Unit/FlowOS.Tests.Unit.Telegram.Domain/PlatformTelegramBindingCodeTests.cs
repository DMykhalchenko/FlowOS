// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Telegram.Domain.Entities;
using Xunit;

namespace FlowOS.Tests.Unit.Telegram.Domain;

/// <summary>
/// #5411 — the binding's <c>code</c> column is 16 characters and the Telegram sign-in path was writing
/// the 19-character SIGN-IN code into it, so every sign-in binding insert failed on production with
/// <c>22001: value too long for type character varying(16)</c>.
/// </summary>
/// <remarks>
/// These are unit tests on the AGGREGATE rather than integration tests on the flow, and that is the
/// whole point. The Web integration suite walks this exact path end to end and was green throughout,
/// because it runs on EF's in-memory provider, which ignores <c>HasMaxLength</c>. A test that cannot
/// fail is not evidence — so the length is enforced in <see cref="PlatformTelegramBinding.Issue"/>,
/// where every store sees it, and asserted here.
/// </remarks>
public sealed class PlatformTelegramBindingCodeTests
{
    private static readonly PlatformActorId Actor = PlatformActorId.From(Guid.NewGuid());
    private static readonly DateTimeOffset Now = new(2026, 9, 8, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public void NewCode_FitsTheColumnExactly()
    {
        for (var i = 0; i < 200; i++)
            Assert.True(
                PlatformTelegramBinding.NewCode().Length <= PlatformTelegramBinding.CodeMaxLength,
                "a generated binding code must fit the column it is written to");
    }

    /// The defect, reproduced with the shape that actually occurred: a 19-character sign-in code.
    /// Production carried 20 of them, every one 19 characters, against a 16-character column.
    [Fact]
    public void Issue_RefusesACodeLongerThanTheColumn()
    {
        var signInShapedCode = new string('a', 19);

        var ex = Assert.Throws<InvalidOperationException>(
            () => PlatformTelegramBinding.Issue(Actor, signInShapedCode, Now));

        Assert.Contains("binding_code_too_long", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Issue_AcceptsACodeExactlyAtTheLimit()
    {
        var code = new string('a', PlatformTelegramBinding.CodeMaxLength);

        var binding = PlatformTelegramBinding.Issue(Actor, code, Now);

        Assert.Equal(code, binding.Code);
    }
}
