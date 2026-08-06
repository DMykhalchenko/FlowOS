namespace FlowOS.Modules.Messenger.Application.Registry;

// Takes the resolved dictionary directly rather than IOptions<T> — the Options binding machinery is
// wired in Infrastructure (MessengerInfrastructureExtensions), so this class, like the rest of
// Application, carries no dependency on Microsoft.Extensions.Options.
public sealed class MessengerTemplateRegistry : IMessengerTemplateRegistry
{
    private readonly MessengerTemplateOptions _options;

    public MessengerTemplateRegistry(MessengerTemplateOptions options) => _options = options;

    public string? Resolve(string templateKey)
        => _options.Templates.TryGetValue(templateKey, out var name) ? name : null;
}
