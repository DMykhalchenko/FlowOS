using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Account;

// Workaround: email delivery not yet configured — logs the reset link instead.
// Remove when transactional email is wired (see #534).
internal sealed class NoOpPasswordResetMailer(ILogger<NoOpPasswordResetMailer> logger) : IPasswordResetMailer
{
    public Task SendAsync(string email, string token)
    {
        var link = $"/account/reset-password?email={Uri.EscapeDataString(email)}&token={Uri.EscapeDataString(token)}";
        logger.LogWarning("Password reset link for {Email}: {Link}", email, link);
        return Task.CompletedTask;
    }
}
