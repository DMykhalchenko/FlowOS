namespace FlowOS.Web.Account;

public interface IPasswordResetMailer
{
    Task SendAsync(string email, string token);
}
