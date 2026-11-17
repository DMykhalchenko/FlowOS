// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Account;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

// #10594 — DEC-158 (#6913): the reset and change-password forms no longer post a confirmation field, so the records they bind to must not require one.
// Bound by the real minimal-API form binder: a positional record parameter without a default is «Missing required value for constructor parameter» → 500.
public sealed class PasswordFormBindingTests
{
    [Fact]
    public async Task ResetAndChangePasswordForms_WithoutAConfirmationField_Bind()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build();
        app.MapPost("/reset", ([FromForm] ResetPasswordRequest request) => Results.Ok($"{request.Password}|{request.ConfirmPassword ?? "none"}")).DisableAntiforgery();
        app.MapPost("/change", ([FromForm] ChangePasswordRequest request) => Results.Ok($"{request.NewPassword}|{request.ConfirmPassword ?? "none"}")).DisableAntiforgery();
        await app.StartAsync();
        var address = app.Urls.First();
        using var client = new HttpClient { BaseAddress = new Uri(address) };

        var reset = await client.PostAsync("/reset", new FormUrlEncodedContent(new Dictionary<string, string> { ["Email"] = "a@b.c", ["Token"] = "t", ["Password"] = "p1" }));
        var change = await client.PostAsync("/change", new FormUrlEncodedContent(new Dictionary<string, string> { ["CurrentPassword"] = "c", ["NewPassword"] = "p2" }));

        Assert.True(reset.StatusCode == System.Net.HttpStatusCode.OK, "reset: " + await reset.Content.ReadAsStringAsync());
        Assert.Contains("p1|none", await reset.Content.ReadAsStringAsync());
        Assert.True(change.StatusCode == System.Net.HttpStatusCode.OK, "change: " + await change.Content.ReadAsStringAsync());
        Assert.Contains("p2|none", await change.Content.ReadAsStringAsync());
        await app.StopAsync();
    }
}
