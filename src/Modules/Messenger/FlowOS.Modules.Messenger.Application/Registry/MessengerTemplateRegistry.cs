namespace FlowOS.Modules.Messenger.Application.Registry;

// Takes the resolved dictionary directly rather than IOptions<T> — the Options binding machinery is
// wired in Infrastructure (MessengerInfrastructureExtensions), so this class, like the rest of
// Application, carries no dependency on Microsoft.Extensions.Options.
//
// Locale fallback mirrors TelegramMessageTemplateResolver (exact locale -> language -> "en"), since
// Messenger copy is FlowOS-owned, not provider-hosted (see IMessengerTemplateRegistry).
public sealed class MessengerTemplateRegistry : IMessengerTemplateRegistry
{
    private readonly MessengerTemplateOptions _options;

    public MessengerTemplateRegistry(MessengerTemplateOptions options) => _options = options;

    public MessengerTemplate? Resolve(string templateKey, string locale)
    {
        if (!_options.Templates.TryGetValue(templateKey, out var definition))
            return null;

        var text = definition.Text.TryGetValue(locale, out var exact)
            ? exact
            : definition.Text.TryGetValue(locale.Split('-')[0], out var byLang)
                ? byLang
                : definition.Text.TryGetValue("en", out var fallback) ? fallback : null;

        return text is null ? null : new MessengerTemplate(text, definition.MessageTag);
    }
}
