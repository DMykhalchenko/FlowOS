// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using Xunit;

namespace FlowOS.Tests.Unit.BuildingBlocks.Application;

// #8027 / owner decision 2026-10-18 — staging writes only to demo.flowos.ua and the mailboxes of its host `.env`; production writes to everybody. Both halves are
// pinned against the Web host's own settings files: a policy that slipped into the base file or into Production.json would silently stop real people's
// letters, and a staging without it would let a test notification reach a real mailbox.
public sealed class EmailRecipientPolicyEnvironmentTests
{
    [Fact]
    public void StagingSwitchesThePolicyOn_ForTheDemoDomain_WithASinkToLookAt()
    {
        var policy = PolicyOf("appsettings.Staging.json");

        Assert.True(policy.GetProperty("Enabled").GetBoolean());
        Assert.Contains("demo.flowos.ua", policy.GetProperty("AllowedDomains").EnumerateArray().Select(d => d.GetString()));
        Assert.False(string.IsNullOrWhiteSpace(policy.GetProperty("SinkHost").GetString()));
    }

    [Fact]
    public void TheBaseFileAndProductionDoNotEnableThePolicy_SoProductionWritesToEverybody()
    {
        foreach (var file in new[] { "appsettings.json", "appsettings.Production.json" })
        {
            var policy = TryPolicyOf(file);
            Assert.False(policy is { } p && p.TryGetProperty("Enabled", out var on) && on.ValueKind == JsonValueKind.True, $"{file} enables the e-mail recipient policy; production must write to everybody.");
        }
    }

    [Fact]
    public void NoAddressOfARealPersonIsWrittenInAnySettingsFile()
    {
        foreach (var file in new[] { "appsettings.json", "appsettings.Staging.json", "appsettings.Production.json", "appsettings.Demo.json", "appsettings.Development.json" })
        {
            var path = Path.Combine(SolutionRoot(), "src", "Web", "FlowOS.Web", file);
            if (!File.Exists(path))
                continue;

            using var document = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip });
            if (!document.RootElement.TryGetProperty("Email", out var email) || !email.TryGetProperty("RecipientPolicy", out var policy))
                continue;

            Assert.False(policy.TryGetProperty("AllowedAddresses", out var list) && list.GetArrayLength() > 0, $"{file} lists mailboxes; they belong in the host .env.");
            Assert.False(policy.TryGetProperty("AllowedAddressesCsv", out var csv) && !string.IsNullOrWhiteSpace(csv.GetString()), $"{file} lists mailboxes; they belong in the host .env.");
        }
    }

    private static JsonElement PolicyOf(string file) =>
        TryPolicyOf(file) ?? throw new Xunit.Sdk.XunitException($"{file} has no Email:RecipientPolicy section.");

    private static JsonElement? TryPolicyOf(string file)
    {
        var path = Path.Combine(SolutionRoot(), "src", "Web", "FlowOS.Web", file);
        Assert.True(File.Exists(path), $"{path} does not exist; the guard reads the Web host's real settings.");

        var document = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip });
        return document.RootElement.TryGetProperty("Email", out var email) && email.TryGetProperty("RecipientPolicy", out var policy)
            ? policy.Clone()
            : null;
    }

    private static string SolutionRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln was not found above the test output directory.");
    }
}
