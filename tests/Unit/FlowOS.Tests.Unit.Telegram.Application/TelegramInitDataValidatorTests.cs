using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FlowOS.Modules.Telegram.Application.MiniApp;
using Xunit;

namespace FlowOS.Tests.Unit.Telegram.Application;

public sealed class TelegramInitDataValidatorTests
{
    private const string BotToken = "123456:test_bot_token";

    private static string BuildInitData(
        long telegramUserId = 99,
        string? firstName = "Alice",
        string? languageCode = "en",
        long? authDateOverride = null,
        string? hashOverride = null,
        bool omitHash = false)
    {
        var authDate = authDateOverride ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var userJson = JsonSerializer.Serialize(new
        {
            id = telegramUserId,
            first_name = firstName,
            language_code = languageCode
        });

        var pairs = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["auth_date"] = authDate.ToString(),
            ["user"] = userJson
        };

        var dataCheckString = string.Join("\n", pairs.Select(p => $"{p.Key}={p.Value}"));

        var webAppDataLabel = "WebAppData"u8.ToArray();
        var secretKey = HMACSHA256.HashData(webAppDataLabel, Encoding.UTF8.GetBytes(BotToken));
        var hash = Convert.ToHexStringLower(HMACSHA256.HashData(secretKey, Encoding.UTF8.GetBytes(dataCheckString)));

        var parts = pairs.Select(p => $"{p.Key}={Uri.EscapeDataString(p.Value)}").ToList();
        if (!omitHash)
            parts.Add($"hash={hashOverride ?? hash}");

        return string.Join("&", parts);
    }

    [Fact]
    public void Valid_initData_returns_valid_result_with_user()
    {
        var initData = BuildInitData(telegramUserId: 42, firstName: "Alice", languageCode: "en");

        var result = TelegramInitDataValidator.Validate(initData, BotToken);

        Assert.True(result.IsValid);
        Assert.NotNull(result.User);
        Assert.Equal(42, result.User.TelegramUserId);
        Assert.Equal("Alice", result.User.FirstName);
        Assert.Equal("en", result.User.LanguageCode);
    }

    [Fact]
    public void Expired_auth_date_returns_invalid()
    {
        var expiredAuthDate = DateTimeOffset.UtcNow.AddSeconds(-301).ToUnixTimeSeconds();
        var initData = BuildInitData(authDateOverride: expiredAuthDate);

        var result = TelegramInitDataValidator.Validate(initData, BotToken);

        Assert.False(result.IsValid);
        Assert.Null(result.User);
    }

    [Fact]
    public void Tampered_hash_returns_invalid()
    {
        var initData = BuildInitData(hashOverride: new string('a', 64));

        var result = TelegramInitDataValidator.Validate(initData, BotToken);

        Assert.False(result.IsValid);
        Assert.Null(result.User);
    }

    [Fact]
    public void Missing_hash_returns_invalid()
    {
        var initData = BuildInitData(omitHash: true);

        var result = TelegramInitDataValidator.Validate(initData, BotToken);

        Assert.False(result.IsValid);
        Assert.Null(result.User);
    }

    [Fact]
    public void Wrong_bot_token_returns_invalid()
    {
        var initData = BuildInitData();

        var result = TelegramInitDataValidator.Validate(initData, "999:wrong_token");

        Assert.False(result.IsValid);
        Assert.Null(result.User);
    }
}
