// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using System.Text.Json.Nodes;
using FlowOS.Modules.Notifications.Application;
using FlowOS.Modules.Notifications.Infrastructure.Email;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Infrastructure;

// #8027 — the three ways the recipient policy could be bypassed WITHOUT any of its own tests going red: the registration hands out the real sender directly, a
// settings key is misspelled so the policy never switches on, or a host `.env` turns it off and nobody sees it. Each is pinned here.
public sealed class EmailChannelRegistrationTests
{
    [Fact]
    public void TheEmailSenderTheApplicationResolvesIsTheRecipientPolicy_NotTheSmtpSenderDirectly()
    {
        var services = new ServiceCollection();
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddOptions();
        services.Configure<EmailOptions>(_ => { });
        services.AddEmailChannel();

        using var provider = services.BuildServiceProvider(validateScopes: true);
        using var scope = provider.CreateScope();

        Assert.IsType<RecipientPolicyEmailSender>(scope.ServiceProvider.GetRequiredService<IEmailSender>());
    }

    [Fact]
    public void TheEmailBlockOfTheStagingFile_BindsIntoEmailOptions_AndAMisspelledKeyBreaksIt()
    {
        var options = Bind(StagingEmailBlock());

        Assert.True(options.RecipientPolicy.Enabled);
        Assert.Contains("demo.flowos.ua", options.RecipientPolicy.AllowedDomains);
        Assert.False(string.IsNullOrWhiteSpace(options.RecipientPolicy.SinkHost));
        Assert.True(options.RecipientPolicy.SinkPort > 0);

        var misspelled = StagingEmailBlock();
        var policy = misspelled["RecipientPolicy"]!.AsObject();
        policy["Enabeld"] = policy["Enabled"]!.DeepClone();
        policy.Remove("Enabled");

        Assert.Throws<JsonException>(() => Bind(misspelled));
    }

    [Fact]
    public void TheStartupLineSaysWhetherThePolicyIsOnOrOff_AndWhatItAllows()
    {
        Assert.StartsWith("E-mail recipient policy: OFF", EmailRecipientPolicyStartupLog.Describe(new EmailRecipientPolicyOptions()));

        var on = EmailRecipientPolicyStartupLog.Describe(new EmailRecipientPolicyOptions
        {
            Enabled = true,
            AllowedDomains = ["demo.flowos.ua"],
            AllowedAddresses = ["a@example.org"],
            AllowedAddressesCsv = "b@example.net, c@example.com;d@example.io",
            SinkHost = "mailpit",
            SinkPort = 1025,
        });

        Assert.StartsWith("E-mail recipient policy: ON", on);
        Assert.Contains("1 allowed domain(s)", on);
        Assert.Contains("4 allowed mailbox(es)", on);
        Assert.Contains("mailpit:1025", on);
        Assert.DoesNotContain("example", on);
    }

    // The Web host's own staging file, read as the host reads it. Unknown keys are an error, not a shrug: that is what turns a typo into a red test.
    private static EmailOptions Bind(JsonNode emailBlock) =>
        emailBlock.Deserialize<EmailOptions>(new JsonSerializerOptions { PropertyNameCaseInsensitive = true, UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow })!;

    private static JsonNode StagingEmailBlock()
    {
        var path = Path.Combine(SolutionRoot(), "src", "Web", "FlowOS.Web", "appsettings.Staging.json");
        Assert.True(File.Exists(path), $"{path} does not exist; the test reads the Web host's real settings.");

        var root = JsonNode.Parse(File.ReadAllText(path), documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip })!;
        var email = root["Email"] ?? throw new Xunit.Sdk.XunitException("appsettings.Staging.json has no Email section.");
        StripDocumentationKeys(email);
        return email;
    }

    // The files document themselves with "//Name" keys; they are not configuration.
    private static void StripDocumentationKeys(JsonNode node)
    {
        if (node is JsonObject obj)
        {
            foreach (var key in obj.Select(p => p.Key).Where(k => k.StartsWith("//", StringComparison.Ordinal)).ToList())
                obj.Remove(key);
            foreach (var child in obj.Select(p => p.Value).OfType<JsonNode>())
                StripDocumentationKeys(child);
        }
    }

    private static string SolutionRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln was not found above the test output directory.");
    }
}
