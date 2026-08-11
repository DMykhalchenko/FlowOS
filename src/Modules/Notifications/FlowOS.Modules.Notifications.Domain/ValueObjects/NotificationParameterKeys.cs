namespace FlowOS.Modules.Notifications.Domain.ValueObjects;

/// <summary>
/// Parameter keys this module gives a meaning of its own, as opposed to the free-form template data a
/// caller may put in the same bag (#3890).
/// </summary>
public static class NotificationParameterKeys
{
    /// <summary>
    /// The address to deliver to, captured when the notification was REQUESTED rather than resolved from
    /// the recipient's account when it is sent (#3915).
    /// </summary>
    /// <remarks>
    /// Only a caller whose recipient may cease to exist between those two moments should set it — today
    /// that is exactly one: the confirmation that an account deletion was carried out, where the account
    /// the address would otherwise be read from is the thing that was deleted. It is scrubbed from the
    /// row the moment delivery is over (<see cref="Entities.NotificationRequest.ForgetRecipientAddress"/>),
    /// so the copy lives for the delivery window and no longer.
    /// </remarks>
    public const string RecipientAddress = "RecipientAddress";
}
